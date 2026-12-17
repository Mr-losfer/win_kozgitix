using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace CMWTAT_DIGITAL.Services
{
    public class UpdateReleaseInfo
    {
        public string TagName { get; set; }
        public Version Version { get; set; }
        public string VersionText { get; set; }
        public string HtmlUrl { get; set; }
        public string AssetName { get; set; }
        public string AssetUrl { get; set; }
        public long AssetSize { get; set; }
    }

    /// <summary>替换当前程序失败（例如目录没有写权限）。</summary>
    public class UpdateApplyException : Exception
    {
        public UpdateApplyException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>
    /// 基于 GitHub Releases 的版本检测与内置直接更新。
    /// 检测：GET /repos/{owner}/{repo}/releases/latest
    /// 下载：优先取 Release 里名为 CMWTAT_Digital_Release.exe 的资产，否则取第一个 .exe
    /// 安装：把正在运行的 exe 改名为 .old，把新 exe 复制到原路径，然后启动新程序并退出。
    /// </summary>
    public static class UpdateService
    {
        /// <summary>当前程序 exe 的完整路径。</summary>
        public static string CurrentExePath
        {
            get { return Assembly.GetExecutingAssembly().Location; }
        }

        /// <summary>把 "v4.0.0" / "4.0.0" 之类的 tag 规范成 4 段 Version。</summary>
        public static Version ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string cleaned = text.Trim();
            int i = 0;
            while (i < cleaned.Length && !char.IsDigit(cleaned[i])) i++;
            cleaned = cleaned.Substring(i);

            StringBuilder sb = new StringBuilder();
            foreach (char c in cleaned)
            {
                if (char.IsDigit(c) || c == '.') sb.Append(c);
                else break;
            }

            string[] parts = sb.ToString().Split(new char[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;

            int[] nums = new int[4];
            for (int n = 0; n < 4; n++)
            {
                if (n < parts.Length)
                {
                    int value;
                    if (!int.TryParse(parts[n], out value)) return null;
                    nums[n] = value;
                }
                else
                {
                    nums[n] = 0;
                }
            }
            return new Version(nums[0], nums[1], nums[2], nums[3]);
        }

        public static bool IsNewer(Version latest, string currentVersionText)
        {
            Version current = ParseVersion(currentVersionText);
            if (latest == null || current == null) return false;
            return latest > current;
        }

        /// <summary>获取最新 Release 信息；任何失败（无网络、404 等）都返回 null，静默跳过。</summary>
        public static async Task<UpdateReleaseInfo> GetLatestReleaseAsync()
        {
            try
            {
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(12);
                    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppConfig.AppUserAgent);
                    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");

                    string text = await client.GetStringAsync(AppConfig.LatestReleaseApiUrl).ConfigureAwait(false);
                    JObject json = JObject.Parse(text);

                    string tag = (string)json["tag_name"];
                    Version version = ParseVersion(tag);
                    if (version == null) return null;

                    UpdateReleaseInfo info = new UpdateReleaseInfo
                    {
                        TagName = tag,
                        Version = version,
                        VersionText = tag.TrimStart('v', 'V'),
                        HtmlUrl = (string)json["html_url"] ?? AppConfig.LatestReleasePageUrl
                    };

                    JArray assets = json["assets"] as JArray;
                    if (assets != null)
                    {
                        JToken preferred = null;
                        JToken firstExe = null;
                        foreach (JToken asset in assets)
                        {
                            string name = (string)asset["name"];
                            if (string.IsNullOrEmpty(name)) continue;
                            if (string.Equals(name, AppConfig.ReleaseAssetName, StringComparison.OrdinalIgnoreCase))
                            {
                                preferred = asset;
                                break;
                            }
                            if (firstExe == null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                firstExe = asset;
                            }
                        }

                        JToken chosen = preferred ?? firstExe;
                        if (chosen != null)
                        {
                            info.AssetName = (string)chosen["name"];
                            info.AssetUrl = (string)chosen["browser_download_url"];
                            long size;
                            if (long.TryParse((chosen["size"] ?? "0").ToString(), out size)) info.AssetSize = size;
                        }
                    }

                    return info;
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 下载更新包到本地缓存目录。progress 回调参数为 0-100，无法获取文件大小时为 -1。
        /// </summary>
        public static async Task<string> DownloadAsync(UpdateReleaseInfo info, IProgress<int> progress)
        {
            if (info == null || string.IsNullOrEmpty(info.AssetUrl))
            {
                throw new InvalidOperationException("No downloadable asset in release");
            }

            Directory.CreateDirectory(AppStorage.UpdateDir);
            string finalPath = Path.Combine(AppStorage.UpdateDir, AppConfig.ReleaseAssetName);
            string tempPath = finalPath + ".part";

            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(info.AssetUrl);
                request.UserAgent = AppConfig.AppUserAgent;
                request.AllowAutoRedirect = true;
                request.Timeout = 20000;
                request.ReadWriteTimeout = 120000;

                using (HttpWebResponse response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false))
                using (Stream input = response.GetResponseStream())
                using (FileStream output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    long total = response.ContentLength;
                    long written = 0;
                    byte[] buffer = new byte[64 * 1024];
                    int read;
                    int lastPercent = -1;

                    while (input != null && (read = await input.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                    {
                        await output.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                        written += read;
                        if (progress != null)
                        {
                            int percent = total > 0 ? (int)(written * 100 / total) : -1;
                            if (percent != lastPercent)
                            {
                                lastPercent = percent;
                                progress.Report(percent);
                            }
                        }
                    }
                    await output.FlushAsync().ConfigureAwait(false);
                }

                if (File.Exists(finalPath)) File.Delete(finalPath);
                File.Move(tempPath, finalPath);
                return finalPath;
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }

        /// <summary>
        /// 用下载好的新 exe 替换当前程序并重启。失败时抛出 UpdateApplyException，旧文件会尽量恢复。
        /// </summary>
        public static void ApplyAndRestart(string newExePath)
        {
            string exePath = CurrentExePath;
            string oldPath = exePath + ".old";

            try
            {
                // 正在运行的 exe 不能直接覆盖，但可以在同卷内改名
                if (File.Exists(oldPath))
                {
                    try { File.Delete(oldPath); } catch { }
                }

                File.Move(exePath, oldPath);
                try
                {
                    File.Copy(newExePath, exePath, true);
                }
                catch
                {
                    // 复制失败就把旧文件改回来，保证程序还能正常启动
                    try
                    {
                        if (!File.Exists(exePath)) File.Move(oldPath, exePath);
                    }
                    catch { }
                    throw;
                }

                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = exePath;
                startInfo.WorkingDirectory = Path.GetDirectoryName(exePath);
                startInfo.UseShellExecute = true;
                Process.Start(startInfo);

                System.Windows.Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                throw new UpdateApplyException(ex.Message, ex);
            }
        }

        /// <summary>
        /// 启动时清理上一次更新留下的 .old 文件和下载缓存。
        /// </summary>
        public static void CleanupAfterUpdate()
        {
            try
            {
                string oldPath = CurrentExePath + ".old";
                if (File.Exists(oldPath)) File.Delete(oldPath);
            }
            catch { }

            try
            {
                if (Directory.Exists(AppStorage.UpdateDir))
                {
                    foreach (string file in Directory.GetFiles(AppStorage.UpdateDir))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
            catch { }
        }
    }
}
