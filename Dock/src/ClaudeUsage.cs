using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace MacWin.Dock
{
    // =====================================================================================
    // Claude plan usage: the same numbers Claude Code shows in /usage.
    // Uses the Claude Code sign-in already on this PC (~/.claude/.credentials.json),
    // only to ask Anthropic for the usage; the token never leaves this request.
    // =====================================================================================

    public class ClaudeUsage
    {
        public class Window { public double Percent; public DateTime? ResetsAt; }

        public Window Session { get; private set; }   // 5-hour limit
        public Window Weekly { get; private set; }    // 7-day limit
        public string Error { get; private set; }
        public DateTime UpdatedAt { get; private set; }
        public event Action Changed;

        readonly Dispatcher ui;
        bool busy;

        static string CredentialsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json");

        public ClaudeUsage(Dispatcher ui)
        {
            this.ui = ui;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            new DispatcherTimer(TimeSpan.FromMinutes(3), DispatcherPriority.Background, (s, e) => Refresh(), ui);
            Refresh();
        }

        /// <summary>Refreshes unless it did so very recently.</summary>
        public void RefreshIfOld() { if ((DateTime.Now - UpdatedAt).TotalSeconds > 45) Refresh(); }

        public void Refresh()
        {
            if (busy) return;
            busy = true;
            Task.Run(() =>
            {
                Window session = null, weekly = null; string error = null;
                try
                {
                    string token = ReadToken(out error);
                    if (token != null)
                    {
                        var req = (HttpWebRequest)WebRequest.Create("https://api.anthropic.com/api/oauth/usage");
                        req.Headers["Authorization"] = "Bearer " + token;
                        req.Headers["anthropic-beta"] = "oauth-2025-04-20";
                        req.UserAgent = "Dock";
                        req.Timeout = 15000;
                        using (var resp = (HttpWebResponse)req.GetResponse())
                        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        {
                            var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.ReadToEnd());
                            session = Parse(json, "five_hour");
                            weekly = Parse(json, "seven_day");
                        }
                    }
                }
                catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.Unauthorized)
                {
                    error = "Abre Claude Code para renovar la sesión";
                }
                catch (WebException ex) when ((int?)(ex.Response as HttpWebResponse)?.StatusCode == 429)
                {
                    error = "Demasiadas consultas: se reintenta en unos minutos";
                }
                catch { error = "Sin conexión"; }

                ui.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    if (session != null || weekly != null) { Session = session; Weekly = weekly; Error = null; UpdatedAt = DateTime.Now; }
                    else Error = error;
                    Changed?.Invoke();
                }));
            });
        }

        static string ReadToken(out string error)
        {
            error = null;
            try
            {
                if (!File.Exists(CredentialsFile)) { error = "Inicia sesión en Claude Code"; return null; }
                var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(CredentialsFile));
                if (!(json.TryGetValue("claudeAiOauth", out var o) && o is Dictionary<string, object> oauth)) { error = "Inicia sesión en Claude Code"; return null; }
                if (oauth.TryGetValue("expiresAt", out var exp) && exp != null)
                {
                    long ms = Convert.ToInt64(exp);
                    if (DateTimeOffset.FromUnixTimeMilliseconds(ms) < DateTimeOffset.UtcNow) { error = "Abre Claude Code para renovar la sesión"; return null; }
                }
                return oauth.TryGetValue("accessToken", out var t) ? t as string : null;
            }
            catch { error = "No se pudo leer la sesión de Claude Code"; return null; }
        }

        static Window Parse(Dictionary<string, object> json, string key)
        {
            if (!json.TryGetValue(key, out var o) || !(o is Dictionary<string, object> d)) return null;
            if (!d.TryGetValue("utilization", out var u) || u == null) return null;
            var w = new Window { Percent = Convert.ToDouble(u, CultureInfo.InvariantCulture) };
            if (d.TryGetValue("resets_at", out var r) && r is string s &&
                DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
                w.ResetsAt = dto.LocalDateTime;
            return w;
        }

        public static string ResetText(DateTime? at)
        {
            if (at == null) return "";
            var t = at.Value;
            var es = new CultureInfo("es-ES");
            if (t.Date == DateTime.Today) return "Se reinicia a las " + t.ToString("H:mm", es);
            if (t.Date == DateTime.Today.AddDays(1)) return "Se reinicia mañana, " + t.ToString("H:mm", es);
            return "Se reinicia el " + t.ToString("dddd H:mm", es);
        }
    }
}
