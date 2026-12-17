using CMWTAT_DIGITAL.Services;
using Microsoft.Win32;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CMWTAT_DIGITAL
{
    /// <summary>
    /// 主窗口「外壳」部分：窗口生命周期、页面切换动画、首次语言选择页、首页语言/账号/主题入口。
    /// </summary>
    public partial class MainWindow
    {
        // 各页面的窗口高度（无边框窗口，按页面内容设定高度）
        private const double HeightOnboarding = 560;
        private const double HeightLogin = 592;
        private const double MainBaseHeight = 560;
        private const double MainRowHeight = 60;

        private AppSettings settings = null;
        private FrameworkElement currentView = null;
        private string pendingLang = AppConfig.DefaultUILanguage;

        // ------------------------------------------------------------------
        // 窗口生命周期
        // ------------------------------------------------------------------

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            CheckWindowsTheme();
            ConsoleLog("Windows Theme Mode is: " + WindowsTheme);

            GetEdition(); // 获取程序版本
            this.titlebarVersion.Text = "V" + ProductVersion;

            settings = SettingsStore.Load();

            ThemeMode savedMode;
            string savedModeText = settings.ThemeMode ?? "System";
            if (Enum.TryParse<ThemeMode>(savedModeText, true, out savedMode))
            {
                themeMode = savedMode;
            }
            else
            {
                themeMode = ThemeMode.System;
            }
            ApplyTheme();

            // 首次打开：先选择语言（默认维吾尔语）
            if (!settings.LanguageChosen)
            {
                ShowLanguageOnboarding();
                return;
            }

            LoadLang(settings.Language);
            if (NotSupportLang)
            {
                // 语言包缺失时已回退到英文，同时把设置改回实际生效的语言
                settings.Language = NowLang;
                SettingsStore.Save(settings);
            }
            ConsoleLog("Startup language: " + NowLang);

            BeginAuthFlow();
        }

        private void Window_Activated(object sender, EventArgs e)
        {
            CheckWindowsTheme();
            ApplyTheme(); // 应用颜色（保持用户选择的主题模式）
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            DelectTempFile();
            if (notifyIcon != null) notifyIcon.Visible = false;
            StopLoginTimers();
        }

        private void MinimizeBtn_Click(object sender, RoutedEventArgs e)
        {
            this.WindowState = WindowState.Minimized;
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        // ------------------------------------------------------------------
        // 页面切换（带淡入 + 上移动画）
        // ------------------------------------------------------------------

        private void ShowView(FrameworkElement view, double height)
        {
            if (currentView == view) return;

            LanguageView.Visibility = view == LanguageView ? Visibility.Visible : Visibility.Collapsed;
            LoginView.Visibility = view == LoginView ? Visibility.Visible : Visibility.Collapsed;
            MainView.Visibility = view == MainView ? Visibility.Visible : Visibility.Collapsed;

            currentView = view;
            this.Height = height;
            AnimateViewIn(view);
        }

        private void AnimateViewIn(FrameworkElement view)
        {
            view.Opacity = 0;
            TranslateTransform transform = view.RenderTransform as TranslateTransform;
            if (transform == null)
            {
                transform = new TranslateTransform(0, 10);
                view.RenderTransform = transform;
            }
            transform.Y = 10;

            CubicEase ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;

            view.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        }

        // ------------------------------------------------------------------
        // 首次运行：语言选择页（默认维吾尔语）
        // ------------------------------------------------------------------

        private void ShowLanguageOnboarding()
        {
            pendingLang = AppConfig.DefaultUILanguage;
            LoadLang(pendingLang); // 默认维吾尔语
            ShowView(LanguageView, HeightOnboarding);
            SetOnboardingSelection(pendingLang);
        }

        private void SetOnboardingSelection(string code)
        {
            switch (code)
            {
                case "ug": LangRadioUg.IsChecked = true; break;
                case "kk": LangRadioKk.IsChecked = true; break;
                case "zh": LangRadioZh.IsChecked = true; break;
                case "en": LangRadioEn.IsChecked = true; break;
            }
        }

        /// <summary>点击语言卡片：立即切换界面语言预览（含 RTL 方向与字体）。</summary>
        private void LangRadio_Checked(object sender, RoutedEventArgs e)
        {
            FrameworkElement element = sender as FrameworkElement;
            string code = element == null ? null : element.Tag as string;
            if (string.IsNullOrEmpty(code)) return;

            if (code == pendingLang && NowLang == code) return;

            pendingLang = code;
            LoadLang(code);
        }

        /// <summary>确认语言：保存设置，进入登录流程。</summary>
        private void LanguageContinue_Click(object sender, RoutedEventArgs e)
        {
            settings.Language = pendingLang;
            settings.LanguageChosen = true;
            SettingsStore.Save(settings);

            LoadLang(pendingLang);
            ConsoleLog("Onboarding language chosen: " + pendingLang);

            BeginAuthFlow();
        }

        // ------------------------------------------------------------------
        // 语言外观（RTL / 字体 / 方向性图标 / 窗口标题）
        // ------------------------------------------------------------------

        private void ApplyLanguageChrome()
        {
            bool rtl = UiTheme.IsRtlLanguage(NowLang);

            if (RootLayout != null)
            {
                RootLayout.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            }

            // 方向性图标：RTL 时行尾箭头指向左
            string chevron = rtl ? "\uE76B" : "\uE72A";
            if (rowChevron1 != null)
            {
                rowChevron1.Text = chevron;
                rowChevron2.Text = chevron;
                rowChevron3.Text = chevron;
            }

            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.Resources["UiFontFamily"] = new FontFamily(UiTheme.GetFontFamilyName(NowLang));
            }

            string title = this.TryFindResource("TitleName") as string;
            if (!string.IsNullOrEmpty(title)) this.Title = title;
        }

        // ------------------------------------------------------------------
        // 主界面工具条：语言切换胶囊 / 主题 / 捐赠
        // ------------------------------------------------------------------

        private void MainLangBtn_Click(object sender, RoutedEventArgs e)
        {
            BuildLangMenu(); // 每次打开都按当前语言重建
            LangPopup.PlacementTarget = MainLangBtn;

            FrameworkElement child = LangPopup.Child as FrameworkElement;
            if (child != null)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double width = child.DesiredSize.Width;
                LangPopup.HorizontalOffset = (MainLangBtn.ActualWidth - width) / 2.0;
            }

            LangPopup.IsOpen = true;
        }

        // ------------------------------------------------------------------
        // 主界面：底部账号区 / 仓库入口
        // ------------------------------------------------------------------

        private void ApplyAccountUi()
        {
            LosferSession session = currentSession ?? SessionStore.Load();
            if (session == null) return;

            string name = session.DisplayName;
            AccountNameText.Text = name;

            string initial = "L";
            if (!string.IsNullOrEmpty(name))
            {
                initial = name.Substring(0, 1).ToUpperInvariant();
            }
            AccountInitial.Text = initial;
        }

        private void AccountLogoutBtn_Click(object sender, RoutedEventArgs e)
        {
            DialogOptions options = new DialogOptions();
            options.Title = GetRes("AccountLogout", "Sign out");
            options.Message = GetRes("LogoutConfirmText", "Sign out of the current account?");
            options.PrimaryText = GetRes("AccountLogout", "Sign out");
            options.PrimaryAction = DoLogout;
            options.CloseText = GetRes("Cancel", "Cancel");
            ShowDialog(options);
        }

        /// <summary>确认退出登录：清除本地会话，回到扫码登录页。</summary>
        private void DoLogout()
        {
            ConsoleLog("Losfer account signed out.");
            SessionStore.Clear();
            currentSession = null;
            HideDialog();
            ShowLoginView();
        }

        private void RepoLinkBtn_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(AppConfig.GitHubRepoUrl);
        }

        // ------------------------------------------------------------------
        // 主界面：窗口高度（隐藏行时相应收缩）
        // ------------------------------------------------------------------

        private double ComputeMainWindowHeight()
        {
            double height = MainBaseHeight;
            if (upgradefullbtn.Visibility == Visibility.Collapsed) height -= MainRowHeight;
            if (rebootlessupdatebtn.Visibility == Visibility.Collapsed) height -= MainRowHeight;
            return height;
        }

        private void RefreshMainWindowHeight()
        {
            if (currentView == MainView)
            {
                this.Height = ComputeMainWindowHeight();
            }
        }
    }
}
