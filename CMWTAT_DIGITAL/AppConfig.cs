using System;

namespace CMWTAT_DIGITAL
{
    /// <summary>
    /// 全局配置：软件内所有仓库地址、账号服务地址都集中在这里。
    /// 更换仓库 / 域名时只需要改这一个文件。
    /// </summary>
    public static class AppConfig
    {
        // ------------------------------------------------------------------
        // GitHub 仓库（更新检测、内置更新、DirectRun 脚本、README 均指向这里）
        // ------------------------------------------------------------------
        public const string GitHubOwner = "Mr-losfer";
        public const string GitHubRepo = "win_kozgitix";
        public const string GitHubBranch = "main";

        public const string GitHubRepoUrl = "https://github.com/" + GitHubOwner + "/" + GitHubRepo;
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest";
        public const string LatestReleasePageUrl = "https://github.com/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest";
        public const string RawRepoBaseUrl = "https://raw.githubusercontent.com/" + GitHubOwner + "/" + GitHubRepo + "/" + GitHubBranch;

        /// <summary>Release 中内置更新优先下载的资产文件名。</summary>
        public const string ReleaseAssetName = "CMWTAT_Digital_Release.exe";

        // ------------------------------------------------------------------
        // Losfer 账号体系（扫码登录）
        // ------------------------------------------------------------------
        public const string LosferBaseUrl = "https://t.losfer.cn";
        public const string LosferQrCodeUrl = LosferBaseUrl + "/api/openlogin/qrcode";
        public const string LosferStatusUrl = LosferBaseUrl + "/api/openlogin/status";
        public const string LosferUserInfoUrl = LosferBaseUrl + "/api/user/getuserinfo?type=more";

        // ------------------------------------------------------------------
        // 通用
        // ------------------------------------------------------------------
        public const string AppUserAgent = "CMWTAT-Digital-Edition/" + "4.0.0.0";
        public const string DonateUrl = "https://cmwtat.cloudmoe.com/donate";
        public const string OfficialSiteUrl = "https://cmwtat.cloudmoe.com";

        /// <summary>启动时显示语言选择页（首次运行）的默认语言：维吾尔语。</summary>
        public const string DefaultUILanguage = "ug";

        /// <summary>主界面语言切换器里优先展示的 4 种语言（其余语言排在后面）。</summary>
        public static readonly string[] PreferredLanguages = { "ug", "kk", "zh", "en" };
    }
}
