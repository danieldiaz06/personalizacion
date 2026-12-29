package com.misapps.dock

import android.Manifest
import android.content.ContentUris
import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.LauncherApps
import android.content.pm.PackageManager
import android.content.pm.ShortcutInfo
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.Process
import android.provider.MediaStore
import android.provider.Settings

/** Un resultado que no es una app. */
sealed interface Cosa {
    val texto: String

    /** «Nueva pestaña de incógnito»: lo que una app ofrece al mantenerla pulsada. */
    class Atajo(override val texto: String, val app: App, val info: ShortcutInfo) : Cosa
    class Ajuste(override val texto: String, val claves: List<String>, val intento: Intent, val paquete: String) : Cosa
    class Archivo(override val texto: String, val simple: String, val carpeta: String, val uri: Uri, val tipo: String) : Cosa
}

class Resultados(val apps: List<App>, val atajos: List<Cosa.Atajo>, val ajustes: List<Cosa.Ajuste>, val archivos: List<Cosa.Archivo>, val ajustesAntes: Boolean)

/**
 * Lo que encuentra el menú además de los nombres de las apps: para qué sirve cada una, sus accesos directos,
 * las pantallas de Ajustes y, si se le da permiso, los archivos. Nada sale del móvil.
 */
class Buscar(private val c: Context, private val apps: Apps) {
    private class Datos(
        val usos: Map<String, List<String>> = emptyMap(),
        val atajos: List<Cosa.Atajo> = emptyList(),
        val ajustes: List<Cosa.Ajuste> = emptyList(),
        val archivos: List<Cosa.Archivo> = emptyList(),
    )

    @Volatile private var datos = Datos()
    @Volatile private var leyendo = false

    /** Lo lee todo en segundo plano y avisa en el hilo de la pantalla. */
    fun leer(alAcabar: () -> Unit) {
        if (leyendo) return
        leyendo = true
        val todas = apps.todas
        Thread {
            try {
                // Primero lo rápido: los archivos pueden ser muchos.
                val d = Datos(intentar(emptyMap()) { usos(todas) }, intentar(emptyList()) { atajos(todas) }, intentar(emptyList()) { ajustes() }, datos.archivos)
                datos = d
                c.mainExecutor(alAcabar)
                if (puedeArchivos()) {
                    datos = Datos(d.usos, d.atajos, d.ajustes, intentar(emptyList()) { archivos() })
                    c.mainExecutor(alAcabar)
                }
            } finally {
                leyendo = false
            }
        }.apply { priority = Thread.MIN_PRIORITY }.start()
    }

    private fun Context.mainExecutor(f: () -> Unit) = android.os.Handler(mainLooper).post(f)

    /** Un fabricante puede quitar o cerrar cualquiera de estas listas: las demás tienen que seguir. */
    private fun <T> intentar(siNo: T, f: () -> T): T = try {
        f()
    } catch (e: Exception) {
        android.util.Log.w("Dock", "Buscador", e)
        siNo
    }

    // ---------- Para qué sirve cada app ----------

    private fun usos(todas: List<App>): Map<String, List<String>> {
        val p = c.packageManager
        val porPaquete = HashMap<String, StringBuilder>()
        for ((categoria, para) in DE_SERIE) {
            for (r in p.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(categoria), 0)) {
                porPaquete.getOrPut(r.activityInfo.packageName) { StringBuilder() }.append(' ').append(para)
            }
        }
        return todas.associate { a ->
            val n = " " + palabras(texto(a.nombre)).joinToString(" ") + " "
            val t = StringBuilder(porPaquete[a.sitio.packageName] ?: "")
            CATEGORIAS[a.categoria]?.let { t.append(' ').append(it) }
            for ((nombres, para) in CONOCIDAS) if (nombres.split('|').any { " $it " in n }) t.append(' ').append(para)
            a.id to palabras(t.toString()).distinct()
        }
    }

    // ---------- Dentro de las apps ----------

    /** Android solo los enseña a la pantalla de inicio puesta. */
    private fun atajos(todas: List<App>): List<Cosa.Atajo> {
        if (!apps.sistema.hasShortcutHostPermission()) return emptyList()
        val q = LauncherApps.ShortcutQuery().setQueryFlags(
            LauncherApps.ShortcutQuery.FLAG_MATCH_DYNAMIC or LauncherApps.ShortcutQuery.FLAG_MATCH_MANIFEST or LauncherApps.ShortcutQuery.FLAG_MATCH_PINNED,
        )
        return apps.sistema.getShortcuts(q, Process.myUserHandle()).orEmpty().filter { it.isEnabled }.mapNotNull { s ->
            val app = todas.find { it.sitio == s.activity } ?: todas.find { it.sitio.packageName == s.`package` } ?: return@mapNotNull null
            val t = (s.longLabel?.takeIf { it.isNotBlank() } ?: s.shortLabel)?.toString() ?: return@mapNotNull null
            Cosa.Atajo(t, app, s)
        }
    }

    // ---------- Ajustes ----------

    private fun ajustes(): List<Cosa.Ajuste> = AJUSTES.mapNotNull { (accion, nombre, claves) ->
        val i = Intent(accion)
        // Solo las que este móvil tiene y deja abrir.
        val a = c.packageManager.resolveActivity(i, PackageManager.MATCH_DEFAULT_ONLY)?.activityInfo ?: return@mapNotNull null
        if (!a.exported || a.permission != null && c.checkSelfPermission(a.permission) != PackageManager.PERMISSION_GRANTED) return@mapNotNull null
        Cosa.Ajuste(nombre, palabras(texto(claves)), i, a.packageName)
    }

    // ---------- Archivos ----------

    fun puedeArchivos(): Boolean =
        if (Build.VERSION.SDK_INT >= 30) Environment.isExternalStorageManager()
        else c.checkSelfPermission(Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED

    /** De la lista que ya lleva Android, los más nuevos primero. */
    private fun archivos(): List<Cosa.Archivo> {
        val todos = MediaStore.Files.getContentUri("external")
        @Suppress("DEPRECATION")
        val ruta = MediaStore.Files.FileColumns.DATA
        val columnas = arrayOf(MediaStore.Files.FileColumns._ID, ruta, MediaStore.Files.FileColumns.MIME_TYPE)
        val v = ArrayList<Cosa.Archivo>()
        // Sin tipo son carpetas o archivos que ninguna app abriría.
        c.contentResolver.query(todos, columnas, "${MediaStore.Files.FileColumns.MIME_TYPE} IS NOT NULL", null, "${MediaStore.Files.FileColumns.DATE_MODIFIED} DESC")?.use {
            while (it.moveToNext() && v.size < 100_000) {
                val r = it.getString(1) ?: continue
                if ("/." in r || "/Android/" in r) continue
                val partes = r.split('/')
                val nombre = partes.last()
                v += Cosa.Archivo(nombre, texto(nombre), partes.getOrElse(partes.size - 2) { "" }, ContentUris.withAppendedId(todos, it.getLong(0)), it.getString(2))
            }
        }
        return v
    }

    // ---------- La búsqueda ----------

    /** `columnas`: las apps que caben en una fila. */
    fun buscar(t: String, columnas: Int): Resultados {
        val d = datos
        val b = texto(t.trim())
        val q = pedidas(b)
        val conPuntos = apps.todas.map { it to puntos(it.nombre, d.usos[it.id].orEmpty(), b, q) }.filter { it.second > 0 }
            .sortedWith(compareBy({ -it.second }, { it.first.nombre.length }))
        val conNombre = conPuntos.count { it.second >= POR_NOMBRE }
        // Las que solo tienen que ver con lo buscado, dos filas como mucho. Si no hay ninguna, quizá sea una errata.
        val suyas = conPuntos.take(maxOf(conNombre, columnas * 2)).map { it.first }.ifEmpty {
            apps.todas.filter { a -> palabras(texto(a.nombre)).let { n -> q.isNotEmpty() && q.all { x -> n.any { cerca(x, it) } } } }.take(columnas)
        }
        fun <T : Cosa> mejores(l: List<T>, claves: (T) -> List<String>) =
            l.map { it to puntos(it.texto, claves(it), b, q) }.filter { it.second > 0 }.sortedWith(compareBy({ -it.second }, { it.first.texto.length })).take(5)

        val atajos = if (b.length < 3) emptyList() else mejores(d.atajos) { palabras(texto(it.app.nombre)) }.map { it.first }
        val ajustes = mejores(d.ajustes) { it.claves }
        val archivos = if (b.length < 2 || q.isEmpty()) emptyList() else d.archivos.filter { a -> q.all { it in a.simple } }
            .sortedBy { if (it.simple.startsWith(b)) 0 else if (todasEn(q, palabras(it.simple))) 1 else 2 }.take(6)
        // «Bluetooth» es antes un ajuste que cualquier app que tenga algo que ver.
        return Resultados(suyas, atajos, ajustes.map { it.first }, archivos, conNombre == 0 && ajustes.firstOrNull()?.second == 100)
    }

    companion object {
        private const val POR_NOMBRE = 60

        private fun texto(t: String) = Apps.simple(t).replace("wi-fi", "wifi")

        private val CORTES = Regex("[^\\p{L}\\p{N}]+")
        private fun palabras(t: String) = t.split(CORTES).filter { it.isNotEmpty() }

        private val VACIAS = setOf("a", "al", "con", "de", "del", "el", "en", "la", "las", "lo", "los", "mi", "mis", "para", "por", "un", "una", "y", "the", "of", "to")

        /** Las palabras de lo buscado que dicen algo: «fondo de pantalla» → fondo, pantalla. */
        private fun pedidas(b: String) = palabras(b).let { todas -> todas.filter { it !in VACIAS }.ifEmpty { todas } }

        private fun todasEn(q: List<String>, en: List<String>) = q.isNotEmpty() && q.all { x -> en.any { it.startsWith(x) } }

        /** 100, igual; 90, su principio; 80, sus palabras; 70, sus iniciales («vsc»); 60, dentro; 40, por lo que hace. 0 es que no. */
        private fun puntos(nombre: String, para: List<String>, b: String, q: List<String>): Int {
            val n = texto(nombre)
            val p = palabras(n)
            return when {
                b.isEmpty() -> 0
                n == b -> 100
                n.startsWith(b) -> 90
                todasEn(q, p) -> 80
                b.length >= 2 && p.joinToString("") { it.take(1) }.startsWith(b) -> 70
                b.length >= 3 && b in n -> POR_NOMBRE
                b.length >= 3 && todasEn(q, p + para) -> 40
                else -> 0
            }
        }

        /** La misma palabra con una errata, también si está a medias. */
        private fun cerca(q: String, p: String): Boolean {
            if (q.length < 4 || p.length < 3 || q[0] != p[0] && !(q[0] == p[1] && q[1] == p[0])) return false
            return (maxOf(3, q.length - 1)..minOf(p.length, q.length + 1)).any { distancia(q, p.take(it)) <= 1 }
        }

        private fun distancia(a: String, b: String): Int {
            val d = Array(a.length + 1) { i -> IntArray(b.length + 1) { j -> if (i == 0 || j == 0) i + j else 0 } }
            for (i in 1..a.length) for (j in 1..b.length) {
                d[i][j] = minOf(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + if (a[i - 1] == b[j - 1]) 0 else 1)
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i][j] = minOf(d[i][j], d[i - 2][j - 2] + 1)
            }
            return d[a.length][b.length]
        }

        /** Las apps que se declaran de cada clase. */
        private val DE_SERIE = listOf(
            Intent.CATEGORY_APP_BROWSER to "navegador internet web paginas",
            Intent.CATEGORY_APP_EMAIL to "correo email mensajes",
            Intent.CATEGORY_APP_MUSIC to "musica canciones audio",
            Intent.CATEGORY_APP_GALLERY to "fotos imagenes galeria videos",
            Intent.CATEGORY_APP_MAPS to "mapas gps direcciones navegar",
            Intent.CATEGORY_APP_MESSAGING to "mensajes sms chat",
            Intent.CATEGORY_APP_CALENDAR to "calendario agenda eventos citas",
            Intent.CATEGORY_APP_CONTACTS to "contactos agenda telefonos",
            Intent.CATEGORY_APP_CALCULATOR to "calculadora cuentas sumar",
            Intent.CATEGORY_APP_MARKET to "tienda aplicaciones instalar descargar",
            "android.intent.category.APP_FILES" to "archivos carpetas documentos descargas explorador",
        )

        private val CATEGORIAS = mapOf(
            ApplicationInfo.CATEGORY_GAME to "juegos jugar",
            ApplicationInfo.CATEGORY_AUDIO to "musica audio sonido",
            ApplicationInfo.CATEGORY_VIDEO to "video peliculas series",
            ApplicationInfo.CATEGORY_IMAGE to "fotos imagenes",
            ApplicationInfo.CATEGORY_SOCIAL to "social chat mensajes redes",
            ApplicationInfo.CATEGORY_NEWS to "noticias",
            ApplicationInfo.CATEGORY_MAPS to "mapas gps direcciones",
        )

        /** Palabras enteras del nombre → con qué más se puede buscar. */
        private val CONOCIDAS = listOf(
            "whatsapp|telegram|signal|messenger|discord|teams|slack|zoom|meet" to "chat mensajes llamadas videollamada",
            "instagram|tiktok|facebook|x|twitter|threads|snapchat|reddit|linkedin" to "redes sociales",
            "youtube|netflix|disney|prime video|max|twitch|vlc" to "video peliculas series",
            "spotify|youtube music|deezer|soundcloud" to "musica canciones podcast",
            "gmail|outlook|thunderbird|proton mail" to "correo email",
            "chrome|firefox|edge|brave|opera|samsung internet|duckduckgo" to "navegador internet web",
            "maps|waze|google maps" to "mapas gps direcciones coche",
            "uber|cabify|bolt|freenow" to "taxi coche viaje",
            "amazon|aliexpress|temu|shein|vinted|wallapop|ebay" to "comprar compras tienda",
            "glovo|just eat|uber eats" to "comida pedir",
            "bbva|santander|caixabanknow|bizum|paypal|revolut|n26|ing|wallet|cartera" to "banco dinero pagar tarjeta",
            "drive|dropbox|onedrive|mega" to "nube archivos documentos copia",
            "word|docs|documentos" to "documento texto escribir",
            "excel|sheets|hojas de calculo" to "hoja calculo tabla",
            "powerpoint|slides|presentaciones" to "presentacion diapositivas",
            "keep|notas|notes|obsidian|notion|onenote" to "notas apuntes escribir lista",
            "recordatorios|tasks|todoist|to do" to "tareas pendientes avisos lista",
            "calendario|calendar|agenda" to "eventos agenda citas",
            "reloj|clock" to "alarma temporizador cronometro hora despertador",
            "camara|camera" to "fotos video foto grabar",
            "ajustes|settings|configuracion" to "ajustes configuracion opciones",
            "telefono|phone" to "llamar llamadas contactos",
            "gymnotes|strava|fit|health|salud" to "gimnasio deporte entrenar ejercicio",
            "claude|chatgpt|gemini|copilot" to "ia inteligencia artificial chat asistente",
            "authenticator|bitwarden|1password|keepassdx" to "contrasenas claves codigos",
        )

        /** Acción de Android, cómo se llama y con qué más se puede buscar. */
        private val AJUSTES = listOf(
            Triple(Settings.ACTION_WIFI_SETTINGS, "Wi-Fi", "internet red inalámbrica wlan contraseña"),
            Triple(Settings.ACTION_BLUETOOTH_SETTINGS, "Bluetooth", "dispositivos emparejar auriculares conectar"),
            Triple(Settings.ACTION_AIRPLANE_MODE_SETTINGS, "Modo avión", "vuelo desconectar"),
            Triple(Settings.ACTION_DATA_ROAMING_SETTINGS, "Red móvil", "datos móviles roaming itinerancia sim operador 4g 5g"),
            Triple("android.settings.DATA_USAGE_SETTINGS", "Uso de datos", "consumo gigas datos móviles"),
            Triple("android.settings.TETHER_SETTINGS", "Compartir internet", "zona wifi punto de acceso hotspot"),
            Triple("android.settings.VPN_SETTINGS", "VPN", "red privada"),
            Triple(Settings.ACTION_DISPLAY_SETTINGS, "Pantalla", "brillo tamaño letra fuente rotación girar apagar resolución hercios"),
            Triple("android.settings.DARK_THEME_SETTINGS", "Modo oscuro", "tema noche negro claro pantalla"),
            Triple(Settings.ACTION_NIGHT_DISPLAY_SETTINGS, "Luz nocturna", "filtro azul noche pantalla"),
            Triple(Intent.ACTION_SET_WALLPAPER, "Fondo de pantalla", "wallpaper papel tapiz imagen"),
            Triple(Settings.ACTION_SOUND_SETTINGS, "Sonido y vibración", "volumen tono llamada silencio audio"),
            Triple("android.settings.ZEN_MODE_SETTINGS", "No molestar", "silencio notificaciones concentración"),
            Triple("android.settings.ALL_APPS_NOTIFICATION_SETTINGS", "Notificaciones de las apps", "avisos silenciar"),
            Triple(Intent.ACTION_POWER_USAGE_SUMMARY, "Batería", "energía consumo carga porcentaje"),
            Triple(Settings.ACTION_BATTERY_SAVER_SETTINGS, "Ahorro de batería", "energía"),
            Triple(Settings.ACTION_INTERNAL_STORAGE_SETTINGS, "Almacenamiento", "espacio memoria liberar borrar lleno"),
            Triple(Settings.ACTION_MANAGE_APPLICATIONS_SETTINGS, "Aplicaciones instaladas", "apps desinstalar permisos forzar detención caché"),
            Triple(Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS, "Aplicaciones predeterminadas", "navegador por defecto apps"),
            Triple(Settings.ACTION_HOME_SETTINGS, "Pantalla de inicio", "launcher lanzador dock"),
            Triple(Settings.ACTION_LOCATION_SOURCE_SETTINGS, "Ubicación", "gps localización"),
            Triple(Settings.ACTION_SECURITY_SETTINGS, "Seguridad", "huella pin patrón bloqueo contraseña cara"),
            Triple("android.settings.PRIVACY_SETTINGS", "Privacidad", "permisos cámara micrófono"),
            Triple(Settings.ACTION_SYNC_SETTINGS, "Cuentas", "sincronización google correo contraseñas"),
            Triple(Settings.ACTION_DATE_SETTINGS, "Fecha y hora", "zona horaria reloj"),
            Triple(Settings.ACTION_LOCALE_SETTINGS, "Idioma", "lengua español inglés región"),
            Triple(Settings.ACTION_INPUT_METHOD_SETTINGS, "Teclado", "escribir corrector gboard"),
            Triple(Settings.ACTION_ACCESSIBILITY_SETTINGS, "Accesibilidad", "talkback ampliar zoom subtítulos letra grande"),
            Triple(Settings.ACTION_CAST_SETTINGS, "Enviar pantalla", "tele tv duplicar transmitir chromecast"),
            Triple(Settings.ACTION_NFC_SETTINGS, "NFC", "pagar contacto"),
            Triple(Settings.ACTION_PRINT_SETTINGS, "Impresión", "imprimir impresora"),
            Triple("android.settings.SYSTEM_UPDATE_SETTINGS", "Actualización del sistema", "actualizar versión android"),
            Triple(Settings.ACTION_DEVICE_INFO_SETTINGS, "Información del teléfono", "modelo versión android número serie imei"),
            Triple(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS, "Opciones de desarrollador", "usb depuración adb programador animaciones"),
        )
    }
}
