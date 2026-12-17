using CMWTAT_DIGITAL.Services;
using System;
using System.Windows;

namespace CMWTAT_DIGITAL
{
    /// <summary>
    /// 版本检测与内置直接更新：
    /// 检测 GitHub Release（AppConfig.LatestReleaseApiUrl）→ 弹窗提示 → 下载 exe 资产（带进度）
    /// → 把当前程序改名 .old、复制新文件到原路径、重启新程序。
    /// </summary>
    public partial class MainWindow
    {
        private bool updateBusy = false;

        /// <summary>检查是否有新版本（失败静默）。</summary>
        private async void CheckUpdateAsync()
        {
            if (currentView != MainView) return;

            UpdateReleaseInfo release = await UpdateService.GetLatestReleaseAsync();
            if (release == null || release.Version == null) return;
            if (!UpdateService.IsNewer(release.Version, ProductVersion)) return;
            if (currentView != MainView) return;

            ConsoleLog("New version available: " + release.VersionText);
            ShowUpdateDialog(release);
        }

        /// <summary>更新提示对话框：立即更新 / 忽略。</summary>
        private void ShowUpdateDialog(UpdateReleaseInfo release)
        {
            string message = GetRes("UpdateText", "A new version is available.")
                + "\r\n\r\n"
                + GetRes("CurrentVersion", "Current Version") + ": " + ProductVersion + "\r\n"
                + GetRes("LatestVersion", "Latest Version") + ": " + release.VersionText;

            DialogOptions options = new DialogOptions();
            options.Title = GetRes("UpdateTitle", "A new version available!");
            options.Message = message;
            options.PrimaryText = GetRes("UpdateNow", "Update Now");
            options.PrimaryKeepsOpen = true;
            options.SecondaryText = GetRes("Ignore", "Ignore");

            UpdateReleaseInfo captured = release;
            if (!string.IsNullOrEmpty(release.AssetUrl))
            {
                options.PrimaryAction = delegate { StartUpdateDownload(captured); };
            }
            else
            {
                // Release 里没有可下载的 exe 资产：点击更新打开 Release 页面
                options.PrimaryAction = delegate { OpenUrl(release.HtmlUrl); };
            }

            ShowDialog(options);
        }

        /// <summary>开始下载并安装更新（对话框切换为进度模式）。</summary>
        private async void StartUpdateDownload(UpdateReleaseInfo release)
        {
            if (updateBusy) return;
            updateBusy = true;

            string downloadingFormat = GetRes("UpdateDownloading", "Downloading update... {0}%");
            EnterDialogProgressMode(false, 0, string.Format(downloadingFormat, 0));

            try
            {
                Progress<int> progress = new Progress<int>(delegate(int percent)
                {
                    if (percent < 0) return;
                    SetDialogProgress(false, percent, string.Format(downloadingFormat, percent));
                });

                string path = await UpdateService.DownloadAsync(release, progress);
                SetDialogProgress(false, 100, GetRes("UpdateInstalling", "Installing update..."));

                try
                {
                    UpdateService.ApplyAndRestart(path);
                }
                catch (UpdateApplyException ex)
                {
                    updateBusy = false;
                    ConsoleLog("Apply update failed: " + ex.Message);

                    DialogOptions failOptions = new DialogOptions();
                    failOptions.Title = GetRes("ErrorTitle", "Error");
                    failOptions.Message = GetRes("UpdateInstallFailed", "Could not replace the running program. Please download it manually:")
                        + "\r\n" + release.HtmlUrl;
                    failOptions.PrimaryText = GetRes("UpdateNow", "Update Now");
                    failOptions.PrimaryAction = delegate { OpenUrl(release.HtmlUrl); };
                    failOptions.CloseText = GetRes("Cancel", "Cancel");
                    ShowDialog(failOptions);
                }
            }
            catch (Exception ex)
            {
                updateBusy = false;
                ConsoleLog("Download update failed: " + ex.Message);

                DialogOptions failOptions = new DialogOptions();
                failOptions.Title = GetRes("ErrorTitle", "Error");
                failOptions.Message = GetRes("UpdateDownloadFailed", "Failed to download the update. Please try again later.");
                failOptions.PrimaryText = GetRes("UpdateNow", "Update Now");
                failOptions.PrimaryAction = delegate { StartUpdateDownload(release); };
                failOptions.CloseText = GetRes("Cancel", "Cancel");
                ShowDialog(failOptions);
            }
        }
    }
}
