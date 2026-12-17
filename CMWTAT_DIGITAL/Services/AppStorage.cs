using Newtonsoft.Json;
using System;
using System.IO;
using System.Text;

namespace CMWTAT_DIGITAL.Services
{
    /// <summary>
    /// 本地设置（语言、主题等），存放在 %LocalAppData%\CMWTAT_Digital\settings.json
    /// </summary>
    public class AppSettings
    {
        /// <summary>界面语言代码，如 ug / kk / zh / en。</summary>
        public string Language { get; set; }

        /// <summary>是否已经完成过首次语言选择。</summary>
        public bool LanguageChosen { get; set; }

        /// <summary>主题模式：System / Dark / Light。</summary>
        public string ThemeMode { get; set; }

        public AppSettings()
        {
            Language = AppConfig.DefaultUILanguage;
            LanguageChosen = false;
            ThemeMode = "System";
        }
    }

    /// <summary>
    /// Losfer 登录会话（用 Windows DPAPI 加密后存放在本地，只有当前 Windows 用户可以解密）。
    /// </summary>
    public class LosferSession
    {
        public long UserId { get; set; }
        public string Username { get; set; }
        public string Nickname { get; set; }
        public string Avatar { get; set; }
        public string Token { get; set; }
        /// <summary>Token 过期时间（Unix 秒）。</summary>
        public long ExpireTime { get; set; }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(Nickname)) return Nickname;
                if (!string.IsNullOrEmpty(Username)) return Username;
                return "Losfer";
            }
        }

        /// <summary>本地判断会话是否仍然有效（未过期，且留 60 秒余量）。</summary>
        public bool IsValid
        {
            get
            {
                long now = AppStorage.UnixNow();
                return !string.IsNullOrEmpty(Token) && ExpireTime > now + 60;
            }
        }
    }

    public static class AppStorage
    {
        public static string RootDir
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMWTAT_Digital");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string SettingsPath { get { return Path.Combine(RootDir, "settings.json"); } }
        public static string SessionPath { get { return Path.Combine(RootDir, "session.dat"); } }
        public static string UpdateDir { get { return Path.Combine(RootDir, "update"); } }

        public static long UnixNow()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }
    }

    public static class SettingsStore
    {
        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(AppStorage.SettingsPath))
                {
                    string json = File.ReadAllText(AppStorage.SettingsPath, Encoding.UTF8);
                    AppSettings s = JsonConvert.DeserializeObject<AppSettings>(json);
                    if (s != null)
                    {
                        if (string.IsNullOrEmpty(s.Language)) s.Language = AppConfig.DefaultUILanguage;
                        if (string.IsNullOrEmpty(s.ThemeMode)) s.ThemeMode = "System";
                        return s;
                    }
                }
            }
            catch
            {
                // 设置文件损坏时直接回退到默认设置
            }
            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                if (settings == null) return;
                string json = JsonConvert.SerializeObject(settings, Formatting.Indented);
                File.WriteAllText(AppStorage.SettingsPath, json, new UTF8Encoding(false));
            }
            catch
            {
                // 写设置失败不应该影响主流程
            }
        }
    }

    public static class SessionStore
    {
        // DPAPI 附加熵：仅用于区分本应用的加密数据
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CMWTAT_Digital_Edition.LosferSession.v1");

        public static void Save(LosferSession session)
        {
            try
            {
                if (session == null) return;
                string json = JsonConvert.SerializeObject(session);
                byte[] plain = Encoding.UTF8.GetBytes(json);
                byte[] cipher = System.Security.Cryptography.ProtectedData.Protect(
                    plain, Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                File.WriteAllBytes(AppStorage.SessionPath, cipher);
            }
            catch
            {
                // 加密保存失败时忽略（下次启动重新登录即可）
            }
        }

        public static LosferSession Load()
        {
            try
            {
                if (!File.Exists(AppStorage.SessionPath)) return null;
                byte[] cipher = File.ReadAllBytes(AppStorage.SessionPath);
                byte[] plain = System.Security.Cryptography.ProtectedData.Unprotect(
                    cipher, Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                string json = Encoding.UTF8.GetString(plain);
                return JsonConvert.DeserializeObject<LosferSession>(json);
            }
            catch
            {
                return null;
            }
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(AppStorage.SessionPath)) File.Delete(AppStorage.SessionPath);
            }
            catch
            {
            }
        }
    }
}
