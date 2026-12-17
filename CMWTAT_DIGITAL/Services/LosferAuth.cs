using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace CMWTAT_DIGITAL.Services
{
    /// <summary>Losfer 接口返回 code != 1 时抛出的业务异常。</summary>
    public class LosferAuthException : Exception
    {
        public LosferAuthException(string message) : base(message) { }
    }

    public class LosferQrCode
    {
        public string Key { get; set; }
        public string QrCodeBase64 { get; set; }
        public long ExpireTime { get; set; }
    }

    public class LosferStatus
    {
        public string Key { get; set; }
        public string Status { get; set; }
        public string UserToken { get; set; }
        public long UserId { get; set; }
    }

    public class LosferUserInfo
    {
        public long Id { get; set; }
        public string Username { get; set; }
        public string Nickname { get; set; }
        public string Avatar { get; set; }
        public int Level { get; set; }
        public string Token { get; set; }
        public long ExpireTime { get; set; }
        public long ExpiresIn { get; set; }
    }

    /// <summary>
    /// Losfer 账号体系（https://t.losfer.cn）扫码登录接口封装。
    /// 流程：获取二维码 → 轮询状态（pending / scanned / rejected / authorized）→ 获取用户信息。
    /// 所有接口通用响应结构 { code, msg, time, data }，仅 code == 1 视为成功。
    /// </summary>
    public static class LosferAuth
    {
        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppConfig.AppUserAgent);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
            return client;
        }

        private static int GetInt(JToken token)
        {
            if (token == null) return -1;
            int value;
            if (int.TryParse(token.ToString(), out value)) return value;
            return -1;
        }

        private static long GetLong(JToken token)
        {
            if (token == null) return 0;
            long value;
            if (long.TryParse(token.ToString(), out value)) return value;
            return 0;
        }

        private static string GetString(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            return token.ToString();
        }

        /// <summary>第一步：获取登录二维码。</summary>
        public static async Task<LosferQrCode> GetQrCodeAsync()
        {
            using (HttpClient client = CreateClient())
            {
                string text = await client.GetStringAsync(AppConfig.LosferQrCodeUrl).ConfigureAwait(false);
                JObject json = JObject.Parse(text);
                if (GetInt(json["code"]) != 1)
                {
                    throw new LosferAuthException(GetString(json["msg"]) ?? "Failed to get QR code");
                }

                JToken data = json["data"];
                if (data == null)
                {
                    throw new LosferAuthException("Empty QR code response");
                }

                LosferQrCode qr = new LosferQrCode
                {
                    Key = GetString(data["key"]),
                    QrCodeBase64 = GetString(data["qrcode_base64"]),
                    ExpireTime = GetLong(data["expire_time"])
                };

                if (string.IsNullOrEmpty(qr.Key) || string.IsNullOrEmpty(qr.QrCodeBase64))
                {
                    throw new LosferAuthException("Incomplete QR code response");
                }

                return qr;
            }
        }

        /// <summary>第二步：轮询扫码状态。</summary>
        public static async Task<LosferStatus> GetStatusAsync(string key)
        {
            using (HttpClient client = CreateClient())
            {
                string url = AppConfig.LosferStatusUrl + "?key=" + Uri.EscapeDataString(key);
                string text = await client.GetStringAsync(url).ConfigureAwait(false);
                JObject json = JObject.Parse(text);
                if (GetInt(json["code"]) != 1)
                {
                    throw new LosferAuthException(GetString(json["msg"]) ?? "Failed to query status");
                }

                JToken data = json["data"];
                if (data == null)
                {
                    throw new LosferAuthException("Empty status response");
                }

                return new LosferStatus
                {
                    Key = GetString(data["key"]) ?? key,
                    Status = GetString(data["status"]),
                    UserToken = GetString(data["user_token"]),
                    UserId = GetLong(data["user_id"])
                };
            }
        }

        /// <summary>第三步：用 user_token 获取用户信息。</summary>
        public static async Task<LosferUserInfo> GetUserInfoAsync(string userToken)
        {
            using (HttpClient client = CreateClient())
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, AppConfig.LosferUserInfoUrl))
                {
                    request.Headers.TryAddWithoutValidation("token", userToken);
                    using (HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false))
                    {
                        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        JObject json = JObject.Parse(text);
                        if (GetInt(json["code"]) != 1)
                        {
                            throw new LosferAuthException(GetString(json["msg"]) ?? "Failed to get user info");
                        }

                        JToken userinfo = json["data"] == null ? null : json["data"]["userinfo"];
                        if (userinfo == null)
                        {
                            throw new LosferAuthException("Empty user info response");
                        }

                        return new LosferUserInfo
                        {
                            Id = GetLong(userinfo["id"]),
                            Username = GetString(userinfo["username"]),
                            Nickname = GetString(userinfo["nickname"]),
                            Avatar = GetString(userinfo["avatar"]),
                            Level = GetInt(userinfo["level"]),
                            Token = GetString(userinfo["token"]) ?? userToken,
                            ExpireTime = GetLong(userinfo["expiretime"]),
                            ExpiresIn = GetLong(userinfo["expires_in"])
                        };
                    }
                }
            }
        }

        /// <summary>
        /// 把接口返回的 data:image/png;base64,... 转成可直接绑定到 Image 的 BitmapImage。
        /// 使用 OnLoad 一次性读入，避免流被回收后图片失效。
        /// </summary>
        public static BitmapImage LoadQrImage(string dataUrl)
        {
            if (string.IsNullOrEmpty(dataUrl)) return null;

            string base64 = dataUrl;
            int comma = dataUrl.IndexOf(',');
            if (dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma >= 0)
            {
                base64 = dataUrl.Substring(comma + 1);
            }

            byte[] bytes = Convert.FromBase64String(base64);
            using (MemoryStream stream = new MemoryStream(bytes))
            {
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
