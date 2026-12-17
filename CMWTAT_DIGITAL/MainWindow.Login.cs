using CMWTAT_DIGITAL.Services;
using Microsoft.Win32;
using OSVersionInfoClass;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace CMWTAT_DIGITAL
{
    /// <summary>
    /// Losfer 扫码登录（t.losfer.cn）与登录态管理。
    /// 启动顺序：首次语言选择 → 本地会话有效则直接进入主界面（后台再校验）→ 否则显示扫码登录页。
    /// </summary>
    public partial class MainWindow
    {
        private LosferSession currentSession = null;

        // 登录页状态
        private string loginKey = null;
        private long loginExpireAt = 0;
        private bool loginRequestingQr = false;
        private bool loginPolling = false;
        private bool loginStopped = true;
        private string loginHintKey = null;
        private DispatcherTimer loginPollTimer;
        private DispatcherTimer loginTickTimer;

        private void InitLoginTimers()
        {
            loginPollTimer = new DispatcherTimer();
            loginPollTimer.Interval = TimeSpan.FromSeconds(3); // 按接口规范每 3 秒轮询一次
            loginPollTimer.Tick += LoginPollTimer_Tick;

            loginTickTimer = new DispatcherTimer();
            loginTickTimer.Interval = TimeSpan.FromSeconds(1);
            loginTickTimer.Tick += LoginTickTimer_Tick;
        }

        private void StopLoginTimers()
        {
            if (loginPollTimer != null) loginPollTimer.Stop();
            if (loginTickTimer != null) loginTickTimer.Stop();
        }

        // ------------------------------------------------------------------
        // 入口：启动后决定去主界面还是登录页
        // ------------------------------------------------------------------

        /// <summary>
        /// 语言确定之后调用：本地有未过期会话 → 直接进主界面并后台校验；
        /// 否则（或会话已过期）→ 显示扫码登录页。
        /// </summary>
        private void BeginAuthFlow()
        {
            LosferSession session = SessionStore.Load();
            if (session != null && session.IsValid)
            {
                currentSession = session;
                ConsoleLog("Losfer session restored for user " + session.UserId);
                EnterMain();
                ValidateSessionAsync(session);
            }
            else
            {
                currentSession = null;
                ShowLoginView();
            }
        }

        /// <summary>进入主界面：切换页面、初始化托盘、加载操作系统列表、开始自动流程。</summary>
        private void EnterMain()
        {
            StopLoginTimers();
            loginStopped = true;

            ShowView(MainView, ComputeMainWindowHeight());
            ApplyAccountUi();

            if (DataContext == null)
            {
                DataContext = new Domain.ViewModel();
            }

            InitNotifyIconIfNeeded();

            ShowLoadingDialog(GetRes("Loading", "Loading"));

            try
            {
                RegistryKey pRegKey = Registry.LocalMachine;
                pRegKey = pRegKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                SystemEdition = pRegKey.GetValue("EditionID").ToString();
            }
            catch
            {
                SystemEdition = OSVersionInfo.Edition;
            }

            UpdateSystemChip();

            CheckWindowsCore();   // 非 Core 版本隐藏“升级到完整版 Windows”
            CheckWindows24H2();   // 24H2 以下隐藏“热补丁权益管理”
            RefreshMainWindowHeight();

            if (App.showhelp == true)
            {
                App.showhelp = false;
                ShowMessageDialog(GetRes("HelpTitle", "Help"), GetRes("HelpText", ""));
            }

            if (App.hiderun == true && App.autoact == true)
            {
                this.Hide();
                if (notifyIcon != null)
                {
                    notifyIcon.ShowBalloonTip(0,
                        GetRes("notifyIconTitle", "CMWTAT"),
                        GetRes("Running", "Running."),
                        WinForms.ToolTipIcon.None);
                }
            }

            Thread loadthread = new Thread(LoadOSList);
            loadthread.IsBackground = true;
            loadthread.Start();
        }

        private void UpdateSystemChip()
        {
            try
            {
                SystemChipText.Text = SystemEdition + " · " + version.Build;
            }
            catch
            {
                SystemChipText.Text = "Windows";
            }
        }

        /// <summary>
        /// 按需创建托盘图标（与原版行为一致：只在 -h 隐藏模式 + -a 自动激活时显示）。
        /// </summary>
        private void InitNotifyIconIfNeeded()
        {
            if (notifyIcon != null) return;
            try
            {
                notifyIcon = new WinForms.NotifyIcon();
                notifyIcon.Text = GetRes("notifyIconTitle", "CMWTAT");
                notifyIcon.Icon = LoadAppIcon();

                WinForms.MenuItem exit = new WinForms.MenuItem("Exit");
                exit.Click += new EventHandler(Exit_Button_Click);
                notifyIcon.ContextMenu = new WinForms.ContextMenu(new WinForms.MenuItem[] { exit });

                if (App.hiderun == true && App.autoact == true)
                {
                    notifyIcon.Visible = true;
                }
            }
            catch (Exception e)
            {
                ConsoleLog("InitNotifyIconIfNeeded failed: " + e.Message);
                notifyIcon = null;
            }
        }

        // ------------------------------------------------------------------
        // 启动时的会话后台校验（token 被服务端注销 / 过期时回到登录页）
        // ------------------------------------------------------------------

        private async void ValidateSessionAsync(LosferSession session)
        {
            try
            {
                LosferUserInfo info = await LosferAuth.GetUserInfoAsync(session.Token);

                session.Nickname = info.Nickname ?? session.Nickname;
                session.Username = info.Username ?? session.Username;
                session.Avatar = info.Avatar ?? session.Avatar;
                if (info.ExpireTime > 0) session.ExpireTime = info.ExpireTime;
                SessionStore.Save(session);

                if (currentSession == session && currentView == MainView)
                {
                    currentSession = session;
                    ApplyAccountUi();
                }
            }
            catch (LosferAuthException e)
            {
                // 服务端明确拒绝（token 失效）：清除本地会话并回到登录页
                ConsoleLog("Session validation rejected: " + e.Message);
                if (currentSession == session && currentView == MainView)
                {
                    SessionStore.Clear();
                    currentSession = null;
                    HideDialog();
                    ShowLoginView();
                }
            }
            catch
            {
                // 网络异常：继续使用本地未过期会话（离线宽容）
            }
        }

        // ------------------------------------------------------------------
        // 登录页
        // ------------------------------------------------------------------

        private void ShowLoginView()
        {
            StopLoginTimers();
            loginKey = null;
            loginExpireAt = 0;
            loginStopped = true;
            loginPolling = false;
            loginRequestingQr = false;
            loginHintKey = null;

            ShowView(LoginView, HeightLogin);

            LoginQrValidityText.Text = "";
            SetLoginHint(null);
            SetLoginQrPlaceholder(true, GetRes("LoginLoading", "Loading..."));

            StartNewQrRequest();
        }

        private void LoginRefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            if (loginRequestingQr) return;
            StartNewQrRequest();
        }

        /// <summary>获取一张新的登录二维码并开始轮询。</summary>
        private async void StartNewQrRequest()
        {
            if (loginRequestingQr) return;
            loginRequestingQr = true;
            loginStopped = false;
            loginPolling = false;

            StopLoginTimers();
            loginKey = null;
            loginExpireAt = 0;

            SetLoginQrPlaceholder(true, GetRes("LoginLoading", "Loading..."));
            LoginQrValidityText.Text = "";
            SetLoginHint(null);

            try
            {
                LosferQrCode qr = await LosferAuth.GetQrCodeAsync();
                if (currentView != LoginView) return;

                loginKey = qr.Key;
                loginExpireAt = qr.ExpireTime;
                loginStopped = false;

                LoginQrImage.Source = LosferAuth.LoadQrImage(qr.QrCodeBase64);
                LoginQrPlaceholder.Visibility = Visibility.Collapsed;
                LoginQrImage.Visibility = Visibility.Visible;

                SetLoginHint("LoginHintPending");
                UpdateLoginValidityText();

                loginPollTimer.Start();
                loginTickTimer.Start();
            }
            catch (Exception e)
            {
                ConsoleLog("GetQrCode failed: " + e.Message);
                if (currentView != LoginView) return;

                // 显示失败状态：占位区留空、状态行提示网络错误，允许点刷新重试
                SetLoginQrPlaceholder(false, "");
                SetLoginHint("LoginHintError");
            }
            finally
            {
                loginRequestingQr = false;
                UpdateLoginRefreshEnabled();
            }
        }

        private void LoginPollTimer_Tick(object sender, EventArgs e)
        {
            if (loginPolling || loginStopped || string.IsNullOrEmpty(loginKey) || currentView != LoginView) return;
            PollLoginStatusAsync();
        }

        /// <summary>轮询扫码状态：pending / scanned / rejected / authorized。</summary>
        private async void PollLoginStatusAsync()
        {
            if (loginPolling) return;
            loginPolling = true;
            try
            {
                if (loginExpireAt > 0 && AppStorage.UnixNow() >= loginExpireAt)
                {
                    OnLoginQrExpired();
                    return;
                }

                LosferStatus status = await LosferAuth.GetStatusAsync(loginKey);
                if (currentView != LoginView || loginStopped) return;

                switch (status.Status)
                {
                    case "pending":
                        SetLoginHint("LoginHintPending");
                        break;
                    case "scanned":
                        SetLoginHint("LoginHintScanned"); // 已扫码，等待手机上确认
                        break;
                    case "rejected":
                        StopLoginTimers();
                        loginStopped = true;
                        SetLoginHint("LoginHintRejected");
                        break;
                    case "authorized":
                        StopLoginTimers();
                        loginStopped = true;
                        SetLoginHint("LoginHintAuthorized");
                        await FinishLoginAsync(status.UserToken, status.UserId);
                        break;
                    default:
                        SetLoginHint("LoginHintPending");
                        break;
                }
            }
            catch (LosferAuthException e)
            {
                ConsoleLog("Login status rejected: " + e.Message);
                if (currentView == LoginView && !loginStopped)
                {
                    StopLoginTimers();
                    loginStopped = true;
                    loginKey = null;
                    LoginQrValidityText.Text = "";
                    SetLoginHint("LoginHintExpired");
                }
            }
            catch
            {
                // 网络抖动：只提示，下个周期继续轮询
                if (currentView == LoginView && !loginStopped)
                {
                    SetLoginHint("LoginHintError");
                }
            }
            finally
            {
                loginPolling = false;
                UpdateLoginRefreshEnabled();
            }
        }

        private void OnLoginQrExpired()
        {
            StopLoginTimers();
            loginStopped = true;
            loginKey = null;
            LoginQrValidityText.Text = "";
            SetLoginHint("LoginHintExpired");
            UpdateLoginRefreshEnabled();
        }

        private void LoginTickTimer_Tick(object sender, EventArgs e)
        {
            if (currentView != LoginView) return;
            if (loginExpireAt <= 0) return;

            long remain = loginExpireAt - AppStorage.UnixNow();
            if (remain <= 0)
            {
                LoginQrValidityText.Text = "";
                if (!loginStopped) OnLoginQrExpired();
                return;
            }
            UpdateLoginValidityText(remain);
        }

        /// <summary>授权成功：获取用户信息 → 保存会话（DPAPI 加密）→ 进入主界面。</summary>
        private async Task FinishLoginAsync(string userToken, long userId)
        {
            if (string.IsNullOrEmpty(userToken))
            {
                SetLoginHint("LoginHintError");
                UpdateLoginRefreshEnabled();
                return;
            }

            try
            {
                LosferUserInfo info = await LosferAuth.GetUserInfoAsync(userToken);
                if (currentView != LoginView) return;

                LosferSession session = new LosferSession();
                session.UserId = info.Id > 0 ? info.Id : userId;
                session.Username = info.Username;
                session.Nickname = info.Nickname;
                session.Avatar = info.Avatar;
                session.Token = info.Token ?? userToken;
                session.ExpireTime = info.ExpireTime > 0 ? info.ExpireTime : AppStorage.UnixNow() + 7 * 24 * 3600;

                SessionStore.Save(session);
                currentSession = session;
                ConsoleLog("Losfer login success: " + session.DisplayName + " (id=" + session.UserId + ")");

                // 稍作停留，让用户看到“登录成功”状态
                await Task.Delay(350);
                if (currentView != LoginView) return;

                EnterMain();
            }
            catch (Exception e)
            {
                ConsoleLog("GetUserInfo failed: " + e.Message);
                if (currentView == LoginView)
                {
                    SetLoginHint("LoginHintError");
                    UpdateLoginRefreshEnabled();
                }
            }
        }

        // ------------------------------------------------------------------
        // 登录页 UI 小工具
        // ------------------------------------------------------------------

        private void SetLoginQrPlaceholder(bool loading, string text)
        {
            LoginQrImage.Visibility = Visibility.Collapsed;
            LoginQrPlaceholder.Visibility = Visibility.Visible;
            LoginQrSpinner.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
            LoginQrPlaceholderText.Text = text ?? "";
            LoginQrPlaceholderText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>设置登录状态行（圆点颜色 + 文案）。key 传 null 时清空。</summary>
        private void SetLoginHint(string key)
        {
            loginHintKey = key;
            if (string.IsNullOrEmpty(key))
            {
                LoginStatusText.Text = "";
                LoginStatusDot.SetResourceReference(Shape.FillProperty, "BorderStrongBrush");
            }
            else
            {
                LoginStatusText.Text = GetRes(key, key);
                bool active = key == "LoginHintScanned" || key == "LoginHintAuthorized";
                LoginStatusDot.SetResourceReference(Shape.FillProperty, active ? "AccentBrush" : "BorderStrongBrush");
            }
            UpdateLoginRefreshEnabled();
        }

        /// <summary>刷新按钮可用性：请求二维码中、已扫码待确认时禁用（避免 key 冲突）。</summary>
        private void UpdateLoginRefreshEnabled()
        {
            if (LoginRefreshBtn == null) return;
            bool canRefresh = !loginRequestingQr && loginHintKey != "LoginHintScanned" && currentView == LoginView;
            LoginRefreshBtn.IsEnabled = canRefresh;
        }

        private void UpdateLoginValidityText()
        {
            UpdateLoginValidityText(loginExpireAt - AppStorage.UnixNow());
        }

        private void UpdateLoginValidityText(long remainSeconds)
        {
            if (remainSeconds < 0) remainSeconds = 0;
            string format = this.TryFindResource("LoginQrValidity") as string;
            if (string.IsNullOrEmpty(format))
            {
                LoginQrValidityText.Text = "";
                return;
            }
            TimeSpan t = TimeSpan.FromSeconds(remainSeconds);
            string display = ((int)t.TotalMinutes).ToString("00") + ":" + t.Seconds.ToString("00");
            LoginQrValidityText.Text = string.Format(format, display);
        }
    }
}
