using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MacWin.Dock
{
    /// <summary>
    /// What the apps menu finds besides the names of the apps: what each app is for, what can be done inside them
    /// (the tasks of their taskbar menu), the pages of Windows' settings and control panel, and files.
    /// Everything comes from lists Windows already has on this PC; nothing leaves it.
    /// </summary>
    static class MenuSearch
    {
        /// <summary>Something to open that isn't an app.</summary>
        public class Item
        {
            public string Title, Plain;
            /// <summary>The app it belongs to (tasks) or the part of the control panel.</summary>
            public string Owner, OwnerId;
            public string Glyph;
            /// <summary>Same target = same result: only the best one is shown.</summary>
            public string Target;
            public bool Page;
            public string[] Words;
            /// <summary>Other ways of asking for it, each one split in words.</summary>
            public string[][] Keys = new string[0][];
            public Action Run;
        }

        // =================================================================== text

        public static string PlainText(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in (s ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
            return sb.Replace("wi-fi", "wifi").ToString();   // written both ways everywhere
        }

        static readonly char[] Breaks = " \u00A0-_.,;()[]:/+&\"'«»¿?¡!".ToCharArray();
        public static string[] Words(string plain) => plain.Split(Breaks, StringSplitOptions.RemoveEmptyEntries);

        static readonly HashSet<string> Empty = new HashSet<string> { "a", "al", "con", "de", "del", "el", "en", "la", "las", "lo", "los", "mi", "mis", "para", "por", "un", "una", "y", "the", "of", "to" };

        /// <summary>The words of a search that say something: "fondo de pantalla" → fondo, pantalla.</summary>
        public static string[] Asked(string plain)
        {
            var all = Words(plain);
            var some = all.Where(w => !Empty.Contains(w)).ToArray();
            return some.Length > 0 ? some : all;
        }

        /// <summary>Every word asked for starts some of these.</summary>
        public static bool AllIn(string[] asked, IEnumerable<string> words) => asked.Length > 0 && asked.All(q => words.Any(w => w.StartsWith(q, StringComparison.Ordinal)));

        /// <summary>The same word with one slip (a letter missing, extra, changed or swapped), also when it isn't finished.</summary>
        public static bool Near(string q, string word)
        {
            if (q.Length < 4 || word.Length < 3) return false;
            bool swapped = q[0] == word[1] && q[1] == word[0];
            if (q[0] != word[0] && !swapped) return false;
            for (int n = Math.Max(3, q.Length - 1); n <= Math.Min(word.Length, q.Length + 1); n++)
                if (Distance(q, word.Substring(0, n)) <= 1) return true;
            return false;
        }

        static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            return d[a.Length, b.Length];
        }

        // =================================================================== what each app is for

        // part of the app's name (whole words) → what it can be asked for
        static readonly string[,] Uses =
        {
            { "chrome|librewolf|firefox|edge|brave|opera|vivaldi|tor browser", "navegador internet web browser paginas google" },
            { "spotify", "musica canciones podcast playlist audio escuchar" },
            { "vlc|reproductor multimedia|windows media player|media player", "video musica peliculas reproducir audio multimedia" },
            { "steam|epic games|roblox player|sklauncher|minecraft|gog galaxy|ea app|ubisoft connect|xbox|heroic|vodka|rustyfiles|juegos", "juegos jugar games lanzador" },
            { "minecraft|sklauncher", "minecraft java" },
            { "counter strike", "juegos jugar games cs2 csgo shooter" },
            { "ds4windows", "mando gamepad playstation control juegos" },
            { "discord|teams|slack|telegram|whatsapp|zoom|rustcord|zapfast", "chat mensajes llamadas videollamada voz reuniones" },
            { "rustcord", "discord" },
            { "zapfast", "whatsapp" },
            { "outlook|thunderbird|correo|mail", "correo email mail mensajes" },
            { "word|libreoffice writer", "documento texto escribir redactar docx office" },
            { "excel|libreoffice calc", "hoja calculo tabla xlsx csv numeros office" },
            { "powerpoint|libreoffice impress", "presentacion diapositivas pptx slides office" },
            { "onenote|obsidian|notas|sticky notes|notion", "notas apuntes escribir markdown" },
            { "bloc de notas|notepad", "texto txt editor notas" },
            { "calendario", "eventos agenda citas fechas" },
            { "recordatorios", "tareas pendientes avisos lista agenda" },
            { "reloj", "alarma temporizador cronometro hora despertador" },
            { "visual studio code|visual studio|sublime|cursor|pycharm|intellij|idle", "codigo programar editor desarrollo ide" },
            { "roblox studio", "crear juegos programar editor" },
            { "github|git bash|git gui|git cmd", "repositorio codigo versiones commit" },
            { "docker|vmware|virtualbox|hyper v", "maquina virtual contenedores virtualizacion servidor" },
            { "terminal|powershell|simbolo del sistema|command prompt|git bash|ubuntu|wsl", "consola comandos shell cmd terminal" },
            { "simbolo del sistema", "cmd" },
            { "ubuntu|wsl", "linux" },
            { "mysql|mysql workbench|dbeaver|pgadmin", "base datos sql" },
            { "filezilla|winscp|cyberduck", "ftp sftp servidor subir archivos" },
            { "putty|rustdesk|anydesk|teamviewer|conexion a escritorio remoto|asistencia rapida", "remoto escritorio conectar control rdp" },
            { "transmission|qbittorrent|jdownloader|utorrent", "descargar descargas torrent" },
            { "7 zip|winrar", "comprimir descomprimir zip rar extraer" },
            { "obs studio", "grabar pantalla directo streaming video captura" },
            { "paint|photoshop|gimp|photocraft|artcraft|krita|figma|canva", "dibujar imagen fotos editar diseño grafico" },
            { "fotos|photos|albumes compartidos", "imagenes galeria fotos ver" },
            { "pdfcraft|acrobat|foxit|sumatra", "pdf documentos leer editar" },
            { "davinci|premiere|clipchamp|capcut|shotcut|kdenlive", "editar video montaje" },
            { "audacity", "editar audio grabar sonido" },
            { "herramienta recortes|snipping", "captura pantalla recortar pantallazo screenshot grabar" },
            { "calculadora", "cuentas sumar operaciones matematicas conversor" },
            { "explorador de archivos|archivos|filee", "carpetas documentos descargas ficheros" },
            { "administrador de tareas", "procesos rendimiento cpu memoria ram cerrar inicio" },
            { "monitor|monitor de recursos|monitor de rendimiento", "fps temperatura cpu gpu rendimiento uso ram" },
            { "nvidia|intel graphics|amd software", "grafica gpu drivers pantalla resolucion" },
            { "revo uninstaller", "desinstalar programas quitar borrar" },
            { "microsoft store", "tienda aplicaciones instalar descargar" },
            { "seguridad de windows", "antivirus defender virus proteccion amenazas" },
            { "windows defender firewall", "cortafuegos red puertos" },
            { "configuracion", "ajustes preferencias opciones" },
            { "panel de control", "ajustes programas desinstalar configuracion" },
            { "minitool|administracion de equipos", "particiones disco formatear" },
            { "liberador de espacio|desfragmentar", "limpiar disco espacio optimizar" },
            { "editor del registro", "regedit" },
            { "servicios", "services" },
            { "visor de eventos", "errores logs registros" },
            { "cloudflare", "vpn warp dns" },
            { "claude|chatgpt|copilot|gemini", "ia inteligencia artificial chat asistente" },
            { "icloud", "nube apple iphone" },
            { "onedrive|google drive|dropbox|mega", "nube archivos copia" },
            { "contrasenas|bitwarden|keepass|1password", "claves contraseñas passwords" },
            { "copias de seguridad", "backup respaldo" },
            { "scan utility|fax y escaner|iprint", "escanear escaner impresora imprimir" },
            { "lupa", "ampliar zoom" },
            { "teclado en pantalla", "teclado virtual" },
            { "mapa de caracteres", "simbolos especiales caracteres" },
            { "python", "programar codigo" },
            { "node js", "javascript npm programar" },
        };

        static readonly Dictionary<string, string> descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>What an app is for: the list above and the description its own program carries.</summary>
        public static string[] About(string plainName, string exe)
        {
            var found = new HashSet<string>();
            string name = " " + string.Join(" ", Words(plainName)) + " ";
            for (int i = 0; i < Uses.GetLength(0); i++)
                if (Uses[i, 0].Split('|').Any(n => name.Contains(" " + n + " "))) found.UnionWith(Words(PlainText(Uses[i, 1])));
            if (exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                if (!descriptions.TryGetValue(exe, out var d))
                {
                    try { d = File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).FileDescription : null; } catch { }
                    descriptions[exe] = d = PlainText(d);
                }
                found.UnionWith(Words(d).Where(w => w.Length > 2 && w != "microsoft" && w != "windows"));
            }
            return found.ToArray();
        }

        // =================================================================== how well something fits

        /// <summary>100 the same, 90 its start, 88-80 its words, 70-55 one of its other names (more if its title has some of the words), 45 loose words. 0 = no.</summary>
        public static int Score(Item it, string q, string[] asked)
        {
            int s = 0;
            if (it.Plain == q) s = 100;
            else if (it.Plain.StartsWith(q, StringComparison.Ordinal)) s = 90;
            else if (q.Length < 3) s = AllIn(asked, it.Words) ? 80 : 0;
            else
            {
                foreach (var k in it.Keys)
                {
                    if (!AllIn(asked, k)) continue;
                    s = Math.Max(s, k.SequenceEqual(asked) ? 70 : k.Length == asked.Length ? 60 : 55);
                    if (s == 70) break;
                }
                // asked for in both places, it is surely what is wanted
                if (AllIn(asked, it.Words)) s = s == 70 ? 88 : 80;
                else if (s > 0) s += 6 * asked.Count(w => it.Words.Any(x => x.StartsWith(w, StringComparison.Ordinal)));
                else if (asked.Length > 1 && AllIn(asked, it.Words.Concat(it.Keys.SelectMany(k => k)))) s = 45;
            }
            return s > 0 && it.Page ? s + 5 : s;
        }

        /// <summary>The best few, without repeating a title or a place.</summary>
        public static List<Item> Best(IEnumerable<Item> items, string q, string[] asked, int max, out int top)
        {
            var titles = new HashSet<string>();
            var targets = new HashSet<string>();
            var list = new List<Item>();
            top = 0;
            foreach (var x in items.Select(i => new { i, s = Score(i, q, asked) }).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.i.Title.Length))
            {
                if (x.i.Target != null && targets.Contains(x.i.Target) || !titles.Add(x.i.Plain)) continue;
                if (x.i.Target != null) targets.Add(x.i.Target);
                if (list.Count == 0) top = x.s;
                list.Add(x.i);
                if (list.Count == max) break;
            }
            return list;
        }

        // =================================================================== Windows' settings

        const string SettingsApp = "windows.immersivecontrolpanel_cw5n1h2txyewy";

        /// <summary>The pages and options of Settings with their search words, from the list Windows' own search makes, and the control panel's tasks.</summary>
        public static List<Item> ReadSettings()
        {
            var list = new List<Item>();
            try { Modern(list); } catch (Exception e) { DockApps.LogError("Buscar en Configuración: " + e.Message); }
            try { Classic(list); } catch (Exception e) { DockApps.LogError("Buscar en el Panel de control: " + e.Message); }
            return list;
        }

        /// <summary>Pages Windows' list still names but that don't open: from other versions, or for hardware or features few computers have.</summary>
        static readonly HashSet<string> Gone = new HashSet<string>(new[] {
            "A9", "C2D", "CloudPC", "Colors2", "DevicesTouch", "Flights", "GamingPosture", "NetworkDirectAccess", "NetworkMobileBroadband", "PCSystemBluetooth", "PCSystemDevices",
            "PrivacyBackgroundApps", "PrivacyGaze", "RationalizedSearchSettings", "SearchIndex", "TimeRegionKeyboard", "UserIntent" }.Select(x => "SettingsPage" + x));

        // the pages that are most often hidden: their name in the policy → their id
        static readonly string[,] Hideable =
        {
            { "recovery", "RestoreRestore" }, { "maps", "Maps" }, { "privacy-feedback", "PrivacySIUFSettings" }, { "privacy-activityhistory", "PrivacyActivityHistory" },
            { "privacy-general", "PrivacyGeneral" }, { "search-permissions", "SearchPermissionsAndHistory" }, { "sync", "AccountsSync" }, { "mobile-devices", "DevicesMobileDevices" },
            { "workplace", "NetworkWorkplace" }, { "findmydevice", "FindMyDevice" },
        };

        /// <summary>The pages that can't be opened here: the ones above and those hidden on this PC (SettingsPageVisibility).</summary>
        static HashSet<string> Closed()
        {
            var set = new HashSet<string>(Gone);
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer"))
                {
                    if (!(k?.GetValue("SettingsPageVisibility") is string rule) || !rule.StartsWith("hide:", StringComparison.OrdinalIgnoreCase)) continue;
                    var names = rule.Substring(5).ToLowerInvariant().Split(';');
                    for (int i = 0; i < Hideable.GetLength(0); i++) if (names.Contains(Hideable[i, 0])) set.Add("SettingsPage" + Hideable[i, 1]);
                }
            return set;
        }

        static void Modern(List<Item> list)
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", SettingsApp, @"LocalState\DeviceSearchCache\SettingsCache.txt");
            if (!File.Exists(file)) return;
            string text;
            using (var f = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) text = f.ReadToEnd();
            var all = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<Dictionary<string, object>>>(text);
            string Get(Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) && v is Dictionary<string, object> x && x.TryGetValue("Value", out var s) ? s as string : null;
            var closed = Closed();
            foreach (var e in all)
            {
                string title = Get(e, "System.Comment");
                // an option can be in several pages: the first one that opens
                var path = e.TryGetValue("SettingPaths", out var p) && p is System.Collections.ArrayList a
                    ? a.OfType<Dictionary<string, object>>().FirstOrDefault(x => Get(x, "System.Setting.PageID") is string id && !closed.Contains(id)) : null;
                string page = path == null ? null : Get(path, "System.Setting.PageID");
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrEmpty(page)) continue;
                string setting = Get(path, "System.Setting.SettingID");
                string font = Get(e, "System.Setting.FontFamily");
                string go = "page=" + page + (string.IsNullOrEmpty(setting) ? "" : "&target=" + setting);
                string keys = Get(e, "System.HighKeywords");
                if (page == "SettingsPageBackground" || title == "Elegir el fondo de escritorio") keys += ";fondo de pantalla";   // what everybody calls it, and Windows doesn't
                var it = Make(title, keys);
                // "Configuración de Bluetooth" is what "bluetooth" asks for
                foreach (var start in new[] { "configuracion de la ", "configuracion del ", "configuracion de " })
                    if (it.Plain.StartsWith(start)) { it.Plain = it.Plain.Substring(start.Length); break; }
                if (it.Plain == "mouse") it.Plain = "raton";
                it.Page = string.IsNullOrEmpty(setting);
                it.Target = go;
                it.Glyph = font == "Segoe Fluent Icons" || font == "Segoe MDL2 Assets" ? Get(e, "System.Setting.Glyph") : null;
                it.Run = () => OpenSetting(go);
                list.Add(it);
            }
        }

        const string AllTasks = "shell:::{ED7BA470-8E54-465E-825C-99712043E01C}";

        static void Classic(List<Item> list)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic i in shell.NameSpace(AllTasks).Items())
            {
                string title = i.Name, path = i.Path;
                if (string.IsNullOrWhiteSpace(title)) continue;
                var keys = i.ExtendedProperty("System.Keywords") as string[];
                var it = Make(title, keys == null ? null : string.Join(";", keys));
                it.Owner = i.ExtendedProperty("System.ApplicationName") as string;
                it.Run = () => OpenTask(path);
                list.Add(it);
            }
        }

        static Item Make(string title, string keys)
        {
            string plain = PlainText(title.Trim());
            var words = Words(plain);
            return new Item
            {
                Title = title.Trim(), Plain = plain, Words = words.Contains("mouse") ? words.Concat(new[] { "raton" }).ToArray() : words,
                Keys = PlainText(keys).Split(';').Where(k => Words(k).Length > 0).Select(Asked).Where(k => k.Length > 0).ToArray()
            };
        }

        /// <summary>Opens a Store app telling it what to show.</summary>
        static void Activate(string appId, string what)
        {
            var m = (IActivation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")));
            Marshal.ThrowExceptionForHR(m.ActivateApplication(appId, what, 0, out _));
        }

        static void OpenSetting(string where)
        {
            try
            {
                Activate(SettingsApp + "!microsoft.windows.immersivecontrolpanel", where);
            }
            catch (Exception e)
            {
                DockApps.LogError("No se pudo abrir " + where + ": " + e.Message);
                try { Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true }); } catch { }
            }
        }

        static void OpenTask(string path)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic i in shell.NameSpace(AllTasks).Items())
                    if ((string)i.Path == path) { i.InvokeVerb(); return; }
            }
            catch (Exception e) { DockApps.LogError("No se pudo abrir la tarea del Panel de control: " + e.Message); }
        }

        // =================================================================== inside the apps

        /// <summary>
        /// The tasks each app puts in its taskbar menu ("Nueva ventana de incógnito", a terminal's profiles, recent projects…).
        /// Windows keeps them in a file per app, named with a number made from the app's id: shell links one after the other.
        /// </summary>
        public static List<Item> ReadTasks(IEnumerable<KeyValuePair<string, string>> apps)
        {
            var list = new List<Item>();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Recent), "CustomDestinations");
            foreach (var app in apps)
            {
                string file = Path.Combine(dir, ListName(app.Key) + ".customDestinations-ms");
                if (!File.Exists(file)) continue;
                try
                {
                    foreach (var link in Links(File.ReadAllBytes(file)))
                    {
                        var it = Make(link.Title, app.Value);
                        it.Owner = app.Value;
                        it.OwnerId = app.Key;
                        it.Target = app.Key + "|" + it.Plain;
                        string id = app.Key;
                        it.Run = () =>
                        {
                            if (link.Order == null) { OpenLink(link.Data); return; }
                            try { Activate(id, link.Order); } catch (Exception e) { DockApps.LogError("No se pudo abrir la tarea: " + e.Message); }
                        };
                        if (!list.Any(x => x.Target == it.Target)) list.Add(it);
                    }
                }
                catch (Exception e) { DockApps.LogError("Tareas de " + app.Value + ": " + e.Message); }
            }
            return list;
        }

        /// <summary>CRC-64 of the app's id in capitals.</summary>
        static string ListName(string appId)
        {
            ulong c = ulong.MaxValue;
            foreach (byte b in Encoding.Unicode.GetBytes(appId.ToUpperInvariant()))
            {
                c ^= b;
                for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? (c >> 1) ^ 0x92C64265D32139A4 : c >> 1;
            }
            return c.ToString("x");
        }

        // how every shell link starts: the size of its header and its class id
        static readonly byte[] LinkStart = { 0x4C, 0, 0, 0, 1, 0x14, 2, 0, 0, 0, 0, 0, 0xC0, 0, 0, 0, 0, 0, 0, 0x46 };

        class Link
        {
            public string Title;
            public byte[] Data;
            /// <summary>What a Store app is told when it is opened from here: its link alone doesn't open it.</summary>
            public string Order;
        }

        static string Text(object link, string set, uint id)
        {
            var key = new PROPERTYKEY(new Guid(set), id);
            if (((IPropertyStore)link).GetValue(ref key, out PROPVARIANT pv) != 0) return null;
            string s = (pv.vt == 31 || pv.vt == 8) && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : null;
            Native.PropVariantClear(ref pv);
            return string.IsNullOrEmpty(s) ? null : s;
        }

        /// <summary>Each link of the file.</summary>
        static IEnumerable<Link> Links(byte[] d)
        {
            for (int at = 0; at + 76 <= d.Length; at++)
            {
                int k = 0;
                while (k < LinkStart.Length && d[at + k] == LinkStart[k]) k++;
                if (k < LinkStart.Length) continue;
                var rest = new byte[d.Length - at];
                Buffer.BlockCopy(d, at, rest, 0, rest.Length);
                string title, order;
                long used;
                object link = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                IStream s = SHCreateMemStream(rest, rest.Length);
                try
                {
                    if (((IPersistStream)link).Load(s) < 0) continue;
                    var pos = Marshal.AllocCoTaskMem(8);
                    try { s.Seek(0, 1, pos); used = Marshal.ReadInt64(pos); } finally { Marshal.FreeCoTaskMem(pos); }
                    title = Text(link, "F29F85E0-4FF9-1068-AB91-08002B27B3D9", 2);   // System.Title
                    order = Text(link, "9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3", 20);  // System.AppUserModel.ActivationContext
                }
                finally { Marshal.ReleaseComObject(s); Marshal.ReleaseComObject(link); }
                if (title != null && title.StartsWith("@"))
                {
                    var sb = new StringBuilder(1024);
                    title = SHLoadIndirectString(title, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null;
                }
                if (used < 76 || used > rest.Length) continue;
                at += (int)used - 1;
                if (string.IsNullOrWhiteSpace(title)) continue;   // a separator
                yield return new Link { Title = title, Order = order, Data = rest.Take((int)used).ToArray() };
            }
        }

        static void OpenLink(byte[] data)
        {
            try
            {
                string file = Path.Combine(Path.GetTempPath(), "Dock-tarea.lnk");
                File.WriteAllBytes(file, data);
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { }   // the user said no to the admin prompt
            catch (Exception e) { DockApps.LogError("No se pudo abrir la tarea: " + e.Message); }
        }

        // =================================================================== files

        class Found
        {
            public string Path, Plain;
            public DateTime When;
        }

        // folders full of files nobody looks for by name (hidden ones and those that start with a dot are left out too)
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "AppData", "node_modules", "obj", "bin", "target", "build", "__pycache__", "venv", "site-packages" };
        const int MaxFiles = 200000, MaxDepth = 14;

        static List<Found> files = new List<Found>();
        static DateTime filesAt = DateTime.MinValue;
        static readonly object filesLock = new object();

        /// <summary>
        /// The names of the files and folders of the user's own folder, kept in memory. Windows' index isn't used: it can be off,
        /// or leave out these folders. Read again when it is a few minutes old.
        /// </summary>
        public static void ReadFiles()
        {
            lock (filesLock)
            {
                if ((DateTime.Now - filesAt).TotalMinutes < 5) return;
                var list = new List<Found>();
                var next = new Queue<KeyValuePair<DirectoryInfo, int>>();
                next.Enqueue(new KeyValuePair<DirectoryInfo, int>(new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), 0));
                while (next.Count > 0 && list.Count < MaxFiles)
                {
                    var at = next.Dequeue();
                    try
                    {
                        foreach (var f in at.Key.EnumerateFileSystemInfos())
                        {
                            if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Name.StartsWith(".")) continue;
                            if (f is DirectoryInfo d)
                            {
                                if (Skip.Contains(d.Name)) continue;
                                if (at.Value < MaxDepth) next.Enqueue(new KeyValuePair<DirectoryInfo, int>(d, at.Value + 1));
                            }
                            list.Add(new Found { Path = f.FullName, Plain = PlainText(f.Name), When = f.LastWriteTime });
                        }
                    }
                    catch { }   // a folder that can't be read
                }
                files = list;
                filesAt = DateTime.Now;
            }
        }

        /// <summary>Files and folders with those words in their name: the ones that start like that first, then the newest.</summary>
        public static List<string> Files(string plain, string[] asked, int max)
        {
            if (plain.Length < 2 || asked.Length == 0) return new List<string>();
            return files.Where(f => asked.All(w => f.Plain.IndexOf(w, StringComparison.Ordinal) >= 0))
                .OrderBy(f => f.Plain.StartsWith(plain, StringComparison.Ordinal) ? 0 : AllIn(asked, Words(f.Plain)) ? 1 : 2).ThenByDescending(f => f.When)
                .Take(max).Select(f => f.Path).ToList();
        }

        // =================================================================== Windows

        [DllImport("shlwapi.dll")] static extern IStream SHCreateMemStream(byte[] data, int size);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder text, int size, IntPtr reserved);

        [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistStream
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            [PreserveSig] int Load(IStream s);
        }

        [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivation
        {
            [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId, [MarshalAs(UnmanagedType.LPWStr)] string args, int options, out uint pid);
        }
    }
}
