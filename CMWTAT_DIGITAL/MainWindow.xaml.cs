using CMWTAT_DIGITAL.Services;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using OSVersionInfoClass;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;

namespace CMWTAT_DIGITAL
{

    static class Constants
    {
        public const string DefaultLang = "en"; // 缺省语言（也是所有缺失键的兜底语言）
    }

    /// <summary>
    /// RunAct / RunInstall 的运行参数。
    /// 由调用方（UI 层）在调用前一次性收集，使逻辑本身不需要读取任何控件。
    /// </summary>
    public class LicenseTaskOptions
    {
        /// <summary>是否为自动模式，false 为手动输入密钥模式。</summary>
        public bool IsAuto { get; set; }

        /// <summary>自动模式下选择的系统版本（对应 SystemEditionText 的文本）。</summary>
        public string SystemEdition { get; set; }

        /// <summary>手动模式下输入的产品密钥（对应 SystemEditionTextInput 的文本）。</summary>
        public string ManualKey { get; set; }
    }

    /// <summary>
    /// RunAct / RunInstall 的执行结果。
    /// 只描述“发生了什么”，由调用方决定如何呈现（对话框、气泡提示或命令行输出）。
    /// </summary>
    public class LicenseTaskResult
    {
        public LicenseTaskResult(string code) : this(code, null)
        {
        }

        public LicenseTaskResult(string code, string systemMessage)
        {
            Code = code;
            SystemMessage = systemMessage;
        }

        /// <summary>
        /// 结果代码，"200" 为成功，其余为错误代码。
        /// 错误提示文本约定保存在语言资源 "ErrorMsg" + Code 中（如 "ErrorMsg-1.1"）。
        /// </summary>
        public string Code { get; private set; }

        /// <summary>附加的系统输出，目前仅错误代码 "-4" 会带上 slmgr 的原始输出。</summary>
        public string SystemMessage { get; private set; }

        /// <summary>是否因为未连接激活服务器而将在下次联网时自动激活。</summary>
        public bool WillActivateLater { get; set; }

        /// <summary>是否执行成功。</summary>
        public bool Succeeded
        {
            get { return Code == "200"; }
        }
    }

    /// <summary>
    /// MainWindow.xaml 的交互逻辑（核心业务部分）。
    /// 界面外壳 / 登录 / 对话框 / 更新 分别拆分在 MainWindow.Shell.cs、MainWindow.Login.cs、
    /// MainWindow.Dialogs.cs、MainWindow.Update.cs 中，这里保留激活相关的业务逻辑。
    /// </summary>
    public partial class MainWindow : Window
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int PrivateExtractIcons(string lpszFile, int nIconIndex, int cxIcon, int cyIcon, IntPtr[] phicon, IntPtr[] piconid, int nIcons, int flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("Kernel32.dll")]
        private static extern bool Wow64EnableWow64FsRedirection(bool Wow64FsEnableRedirection);//重定向

        public struct Frequency
        {
            public int ID { get; set; }
            public string DisplayOS { get; set; }
        }

        public static void ConsoleLog(string log_text = "")
        {
            Console.WriteLine(log_text);
            if (App.log2file == true)
            {
                WriteLog(log_text);
            }
        }

        public static void WriteLog(string strLog)
        {
            string sFilePath = AppDomain.CurrentDomain.BaseDirectory;
            string sFileName = "CMWTAT-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log";
            sFileName = sFilePath + sFileName; //文件的绝对路径
            if (!Directory.Exists(sFilePath))//验证路径是否存在
            {
                Directory.CreateDirectory(sFilePath);
                //不存在则创建
            }
            FileStream fs;
            StreamWriter sw;
            if (File.Exists(sFileName))
            //验证文件是否存在，有则追加，无则创建
            {
                fs = new FileStream(sFileName, FileMode.Append, FileAccess.Write);
            }
            else
            {
                fs = new FileStream(sFileName, FileMode.Create, FileAccess.Write);
            }
            sw = new StreamWriter(fs);
            sw.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + "   ---   " + strLog);
            sw.Close();
            fs.Close();
        }

        string tempfile = Path.GetTempPath() + @"CMWTAT_DIGITAL\";

        public void DelectTempFile()
        {
            if (Directory.Exists(tempfile))
            {
                try
                {
                    FileAttributes attr = File.GetAttributes(tempfile);
                    if (attr == FileAttributes.Directory)
                    {

                        Directory.Delete(tempfile, true);

                    }
                    else
                    {
                        File.Delete(tempfile);
                    }
                }
                catch (Exception e)
                {
                    ConsoleLog("DelectTempFile:" + e.Message);
                }
            }
        }

        public void ExportTempFile()
        {
            if (Directory.Exists(tempfile))
            {
                ConsoleLog("找到已存在的缓存，开始删除");
                DelectTempFile();
                ConsoleLog("删除操作完毕");
                if (Directory.Exists(tempfile))
                {
                    ConsoleLog("[警告] 检测到文件依旧存在");
                }
            }

            ConsoleLog("开始创建缓存目录");
            if (Directory.Exists(tempfile) == false)
            {
                Directory.CreateDirectory(tempfile);
            }
            ConsoleLog("创建缓存目录完毕");

            ConsoleLog("开始写入缓存文件");
            File.WriteAllBytes(tempfile + "ClipUp" + ".exe", Properties.Resources.ClipUp);
            ConsoleLog("写入缓存文件完毕");
        }

        public static string LocalLang = Constants.DefaultLang;
        public static string NowLang = LocalLang;
        ResourceDictionary langRd = null; //语言资源字典
        public static CultureInfo currentCultureInfo = CultureInfo.CurrentCulture; //获取系统语言
        public static bool NotSupportLang = false;
        public static Version version = OSVersionInfo.VersionWithoutEKB;

        /// <summary>
        /// 加载指定语言（支持热加载）。
        /// 同时负责：RTL 方向、字体、窗口标题、语言菜单勾选、主题按钮提示、热补丁对话框文案。
        /// </summary>
        public void LoadLang(string LangName = Constants.DefaultLang)
        {

            try
            {
                //根据名字载入语言文件
                langRd = System.Windows.Application.LoadComponent(new Uri(@"/CMWTAT_DIGITAL;component/Lang\" + LangName + ".xaml", UriKind.Relative)) as ResourceDictionary;
                NowLang = LangName;
                if (LangName != Constants.DefaultLang)
                {
                    LocalLang = LangName;
                }
                NotSupportLang = false;
            }
            catch
            {
                NotSupportLang = true;
                langRd = System.Windows.Application.LoadComponent(new Uri(@"/CMWTAT_DIGITAL;component/Lang\" + Constants.DefaultLang + ".xaml", UriKind.Relative)) as ResourceDictionary;
                NowLang = Constants.DefaultLang;
            }

            if (langRd != null)
            {
                //如果已使用其他语言,先清空
                if (this.Resources.MergedDictionaries.Count > 0)
                {
                    this.Resources.MergedDictionaries.Clear();
                }
                this.Resources.MergedDictionaries.Add(langRd);
            }

            ApplyLanguageChrome();           // RTL / 字体 / 方向性图标 / 窗口标题
            UpdateThemeSwitchButton();       // 语言变了，主题按钮的工具提示要跟着刷新
            BuildLangMenu();                 // 重建语言菜单：勾选项要指向新语言
            RefreshRebootlessUpdateDialog(); // 热补丁对话框的正文和主按钮文字是代码拼的，不会自动跟着语言走
        }

        private static List<string> availableLangs = null; // 编译期就定死了，检测一次即可

        /// <summary>
        /// 动态检测程序里编译进了哪些语言：直接枚举 .g.resources 里的 lang/*.baml。
        /// ug / kk / zh / en 排在前面（AppConfig.PreferredLanguages），其余按字母序排在后面。
        /// </summary>
        private static List<string> GetAvailableLangs()
        {
            if (availableLangs != null)
            {
                return availableLangs;
            }

            List<string> langs = new List<string>();

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                System.Resources.ResourceManager rm =
                    new System.Resources.ResourceManager(asm.GetName().Name + ".g", asm);
                System.Resources.ResourceSet res = rm.GetResourceSet(CultureInfo.InvariantCulture, true, true);

                if (res != null)
                {
                    const string prefix = "lang/"; // WPF 会把资源键统一转成小写、并用正斜杠
                    const string suffix = ".baml";

                    System.Collections.IDictionaryEnumerator en = res.GetEnumerator();
                    while (en.MoveNext())
                    {
                        string key = en.Key as string;
                        if (key != null && key.StartsWith(prefix) && key.EndsWith(suffix))
                        {
                            langs.Add(key.Substring(prefix.Length, key.Length - prefix.Length - suffix.Length));
                        }
                    }
                }
            }
            catch (Exception e)
            {
                ConsoleLog("Failed to enumerate languages: " + e.Message);
            }

            if (langs.Count == 0)
            {
                langs.Add(Constants.DefaultLang); // 兜底，至少别弹出一个空菜单
            }

            // 优先语言排前面
            List<string> ordered = new List<string>();
            foreach (string pref in AppConfig.PreferredLanguages)
            {
                string match = langs.Find(delegate(string x) { return string.Equals(x, pref, StringComparison.OrdinalIgnoreCase); });
                if (match != null && !ordered.Contains(match)) ordered.Add(match);
            }
            langs.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string l in langs)
            {
                if (!ordered.Contains(l)) ordered.Add(l);
            }

            availableLangs = ordered;
            return ordered;
        }

        /// <summary>
        /// 读取某个语言包自报的名字（LanguageName），例如 zh -> 简体中文。
        /// 语言包里没写就退回显示语言代码。
        /// </summary>
        private static string GetLangDisplayName(string langCode)
        {
            try
            {
                ResourceDictionary rd = System.Windows.Application.LoadComponent(
                    new Uri(@"/CMWTAT_DIGITAL;component/Lang\" + langCode + ".xaml", UriKind.Relative)) as ResourceDictionary;

                string name = rd == null ? null : rd["LanguageName"] as string;
                return string.IsNullOrEmpty(name) ? langCode : name;
            }
            catch
            {
                return langCode;
            }
        }

        /// <summary>
        /// 重建首页语言切换菜单（Popup 里的列表），当前语言那一项用对勾标出。
        /// </summary>
        private void BuildLangMenu()
        {
            if (LangMenuPanel == null)
            {
                return; // InitializeComponent() 之前
            }

            LangMenuPanel.Children.Clear();

            foreach (string code in GetAvailableLangs())
            {
                string displayName = GetLangDisplayName(code);
                bool isCurrent = string.Equals(code, NowLang, StringComparison.OrdinalIgnoreCase);

                Grid content = new Grid();
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock nameText = new TextBlock();
                nameText.Text = displayName;
                nameText.FontSize = 13;
                nameText.VerticalAlignment = VerticalAlignment.Center;
                nameText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                if (isCurrent) nameText.FontWeight = FontWeights.SemiBold;

                TextBlock check = new TextBlock();
                check.FontFamily = new FontFamily("Segoe MDL2 Assets");
                check.Text = isCurrent ? "\uE73E" : "";
                check.FontSize = 11;
                check.VerticalAlignment = VerticalAlignment.Center;
                check.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                Grid.SetColumn(check, 1);

                content.Children.Add(nameText);
                content.Children.Add(check);

                Button item = new Button();
                item.Style = (Style)this.FindResource("LangMenuItemButton");
                item.Content = content;
                item.Tag = code;
                item.Click += LangMenuItem_Click;
                LangMenuPanel.Children.Add(item);
            }
        }

        /// <summary>
        /// 语言菜单项被点击：热切到对应语言，并写入本地设置。
        /// </summary>
        private void LangMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string code = button == null ? null : button.Tag as string;

            if (LangPopup != null)
            {
                LangPopup.IsOpen = false;
            }

            if (string.IsNullOrEmpty(code) || string.Equals(code, NowLang, StringComparison.OrdinalIgnoreCase))
            {
                return; // 点的就是当前语言，不用折腾
            }

            ConsoleLog("Language switched to: " + code);
            LoadLang(code);

            if (settings != null)
            {
                settings.Language = NowLang;
                settings.LanguageChosen = true;
                SettingsStore.Save(settings);
            }
        }

        /// <summary>当前主题模式：System（跟随系统）/ Dark / Light。默认跟随系统。</summary>
        private ThemeMode themeMode = ThemeMode.System;

        /// <summary>应用当前主题（黑白蓝调色板由 Services.UiTheme 负责替换）。</summary>
        private void ApplyTheme()
        {
            UiTheme.Apply(themeMode);
            UpdateThemeSwitchButton();
        }

        /// <summary>
        /// 让首页主题按钮的图标和工具提示与当前主题模式保持一致。
        /// 切换主题之后、以及切换语言（LoadLang）之后都需要调用。
        /// </summary>
        private void UpdateThemeSwitchButton()
        {
            if (themeSwitchBtn == null || themeSwitchIcon == null)
            {
                return; // InitializeComponent() 之前
            }

            string modeKey;

            if (themeMode == ThemeMode.Dark)
            {
                themeSwitchIcon.Text = "\uE708";  // 月亮：深色
                modeKey = "ThemeMode_Dark";
            }
            else if (themeMode == ThemeMode.Light)
            {
                themeSwitchIcon.Text = "\uE706";  // 太阳：亮色
                modeKey = "ThemeMode_Light";
            }
            else
            {
                themeSwitchIcon.Text = "\uE770";  // 跟随系统
                modeKey = "ThemeMode_System";
            }

            // 语言资源可能还没载入（Window_Activated 早于 Window_Loaded），
            // 此时先跳过，LoadLang() 载入语言之后会再刷新一次。
            string tipFormat = this.TryFindResource("ThemeSwitchToolTip") as string;
            string modeName = this.TryFindResource(modeKey) as string;

            if (tipFormat != null && modeName != null)
            {
                themeSwitchBtn.ToolTip = string.Format(tipFormat, modeName); // 切换主题 (当前：跟随系统)
            }
        }

        /// <summary>
        /// 首页主题切换按钮：在 跟随系统 -> 深色 -> 亮色 -> 跟随系统 三态之间循环。
        /// </summary>
        private void themeSwitchBtn_Click(object sender, RoutedEventArgs e)
        {
            if (themeMode == ThemeMode.System)
            {
                themeMode = ThemeMode.Dark;
            }
            else if (themeMode == ThemeMode.Dark)
            {
                themeMode = ThemeMode.Light;
            }
            else
            {
                themeMode = ThemeMode.System;
            }

            ConsoleLog("Theme Mode switched to: " + themeMode.ToString());

            ApplyTheme();

            if (settings != null)
            {
                settings.ThemeMode = themeMode.ToString();
                SettingsStore.Save(settings);
            }
        }

        string ProductVersion = "0.0.0.0"; // 存储程序版本

        /// <summary>
        /// 获取当前版本
        /// </summary>
        private void GetEdition()
        {
            Assembly assembly = Assembly.GetExecutingAssembly();

            ConsoleLog("AppAssemblyFullName: " + assembly.FullName);

            AssemblyCopyrightAttribute copyright = (AssemblyCopyrightAttribute)
            Attribute.GetCustomAttribute(assembly, typeof(AssemblyCopyrightAttribute));
            AssemblyDescriptionAttribute description = (AssemblyDescriptionAttribute)
            Attribute.GetCustomAttribute(assembly, typeof(AssemblyDescriptionAttribute));

            ProductVersion = assembly.GetName().Version.ToString();

            ConsoleLog("AppDescription: " + description.Description);
            ConsoleLog("AppCopyright: " + copyright.Copyright);
            ConsoleLog("AppProductVersion: " + ProductVersion);
        }

        public string SystemEdition = OSVersionInfo.Edition;

        // 仅用于日志诊断；实际配色由 ApplyTheme() / UiTheme 负责
        string WindowsTheme = "Light";

        WinForms.NotifyIcon notifyIcon;

        public void CheckWindowsTheme()
        {
            var uiSettings = new Windows.UI.ViewManagement.UISettings();
            Windows.UI.Color Wcolor = uiSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
            System.Drawing.Color Scolor = System.Drawing.Color.FromArgb(Wcolor.R, Wcolor.G, Wcolor.B);
            float lightness = Scolor.GetBrightness(); // 亮度

            if (lightness > 0.75)
            {
                WindowsTheme = "Light";
            }
            else
            {
                WindowsTheme = "Dark";
            }
        }

        public MainWindow()
        {
            InitializeComponent();
            InitLoginTimers();
            LoadTitleBarIcon();
        }

        private void LoadTitleBarIcon()
        {
            try
            {
                var exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                var hIcons = new IntPtr[1];
                PrivateExtractIcons(exePath, 0, 256, 256, hIcons, null, 1, 0);
                if (hIcons[0] != IntPtr.Zero)
                {
                    TitleBarIcon.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        hIcons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    DestroyIcon(hIcons[0]);
                }
            }
            catch { }
        }

        JArray ositems;
        int now_os_index = 0;
        string checked_os = "unknow";

        bool is_auto = true; //是否为自动模式，false为手动

        public static string StaticServerDomain = "https://uwa-static.cloudmoe.com"; // 静态服务器
        public static string MainServerDomain = "https://cmwtat.cloudmoe.com"; // 主要服务器
        public static string BackupServerDomain = "https://kms.kumo.moe"; // 备用服务器

        private void LoadOSList()
        {
            int is_selected = 0; //是否已经自动选择,0未选择，1普通模式，2实验模式，3离线KMS模式

            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                if (currentView != MainView) return;
                ShowLoadingDialog(GetRes("Loading", "Loading"));
            }));

            try
            {
                string json;
                try
                {
                    json = GetHttpWebRequest(MainServerDomain + "/api/digital?list=1&ver=4"); // 主要服务器
                }
                catch (Exception e)
                {
                    ConsoleLog("MainServer:" + MainServerDomain + " is not working.");
                    ConsoleLog("Error Message:" + e.Message);
                    ConsoleLog("Ready to use BackupServer:" + BackupServerDomain);
                    json = GetHttpWebRequest(BackupServerDomain + "/api/digital?list=1&ver=4"); // 备用服务器
                }
                JObject jsonobj = JObject.Parse(json);
                List<Frequency> list = new List<Frequency>();
                Frequency freq = new Frequency();
                ositems = (JArray)jsonobj["OS"];

                for (int i = 0; i < ositems.Count(); i++)
                {
                    freq.ID = i;
                    freq.DisplayOS = jsonobj["OS"][i].ToString();

                    //按照优先级判断，如果已经自动选择则忽略新的
                    //选择带版本号
                    if (String.Equals(jsonobj["OS"][i].ToString(), SystemEdition + version.Build, StringComparison.CurrentCultureIgnoreCase) && is_selected == 0)
                    {
                        now_os_index = i;
                        checked_os = SystemEdition + version.Build;
                        is_selected = 1;
                    }

                    //选择带版本号Offline-KMS
                    if (String.Equals(jsonobj["OS"][i].ToString(), "(Offline-KMS) " + SystemEdition + version.Build, StringComparison.CurrentCultureIgnoreCase) && is_selected == 0)
                    {
                        now_os_index = i;
                        checked_os = "(Offline-KMS) " + SystemEdition + version.Build;
                        is_selected = 3;
                    }

                    //选择不带版本号
                    if (String.Equals(jsonobj["OS"][i].ToString(), SystemEdition, StringComparison.CurrentCultureIgnoreCase) && is_selected == 0)
                    {
                        now_os_index = i;
                        checked_os = SystemEdition;
                        is_selected = 1;
                    }

                    //选择不带版本号Offline-KMS
                    if (String.Equals(jsonobj["OS"][i].ToString(), "(Offline-KMS) " + SystemEdition, StringComparison.CurrentCultureIgnoreCase) && is_selected == 0)
                    {
                        now_os_index = i;
                        checked_os = "(Offline-KMS) " + SystemEdition;
                        is_selected = 3;
                    }

                    //选择不带版本号实验
                    if (String.Equals(jsonobj["OS"][i].ToString(), "(Experimental) " + SystemEdition, StringComparison.CurrentCultureIgnoreCase) && is_selected == 0)
                    {
                        now_os_index = i;
                        checked_os = "(Experimental) " + SystemEdition;
                        is_selected = 2;
                    }
                    list.Add(freq);
                }

                bool aborted = false;
                actbtn.Dispatcher.Invoke(new Action(() =>
                {
                    if (currentView != MainView) { aborted = true; return; }

                    this.SystemEditionText.ItemsSource = list;//控件的ID

                    if (is_selected == 0)//没有匹配
                    {
                        this.SystemEditionText.SelectedIndex = 0;
                        ShowMessageDialog((string)this.Resources["Attention"],
                            (string)this.Resources["May_be_not_be_supported"] + "\r\n(" + (string)this.Resources["System_Edition"] + ": " + SystemEdition + version.Build + ")");
                    }
                    else if (is_selected == 2)//只找到实验性
                    {
                        this.SystemEditionText.SelectedIndex = now_os_index;
                        ShowMessageDialog((string)this.Resources["Attention"],
                            (string)this.Resources["Only_find_experimental"] + "\r\n(" + (string)this.Resources["System_Edition"] + ": " + SystemEdition + version.Build + ")");
                    }
                    else if (is_selected == 3)//只找到长期KMS
                    {
                        this.SystemEditionText.SelectedIndex = now_os_index;
                        ShowMessageDialog((string)this.Resources["Attention"],
                            (string)this.Resources["Only_find_ltok"] + "\r\n(" + (string)this.Resources["System_Edition"] + ": " + SystemEdition + version.Build + ")");
                    }
                    else
                    {
                        this.SystemEditionText.SelectedIndex = now_os_index;
                        HideDialog();
                    }
                }));

                if (aborted) return;

                if (App.autoact == true)//自动激活
                {
                    Thread actthread = new Thread(RunActWithUI);
                    switch (is_selected)
                    {
                        case 1: //正常
                            actthread.Start();
                            break;
                        case 2: //实验性
                            if (App.expact == true)
                            {
                                actbtn.Dispatcher.Invoke(new Action(() =>
                                {
                                    HideDialog();
                                }));
                                actthread.Start();
                            }
                            else
                            {
                                if (App.hiderun == true)
                                {
                                    int tipShowMilliseconds = 0;
                                    string tipTitle = (string)this.Resources["notifyIconTitle"];
                                    string tipContent = (string)this.Resources["notify_May_be_not_be_supported_try"]; //提示不支持可尝试实验性
                                    WinForms.ToolTipIcon tipType = WinForms.ToolTipIcon.None;
                                    notifyIcon.ShowBalloonTip(tipShowMilliseconds, tipTitle, tipContent, tipType);
                                    Exit_Button_Click(null, null);//退出
                                }
                            }
                            break;
                        default:
                            if (App.hiderun == true)
                            {
                                int tipShowMilliseconds = 0;
                                string tipTitle = (string)this.Resources["notifyIconTitle"];
                                string tipContent = (string)this.Resources["notify_May_be_not_be_supported_exit"]; //提示不支持并退出（实验性开启）
                                WinForms.ToolTipIcon tipType = WinForms.ToolTipIcon.None;
                                notifyIcon.ShowBalloonTip(tipShowMilliseconds, tipTitle, tipContent, tipType);
                                Exit_Button_Click(null, null);//退出
                            }
                            break;
                    }
                }
            }
            catch
            {
                actbtn.Dispatcher.Invoke(new Action(() =>
                {
                    if (currentView != MainView) return;
                    HideDialog();
                    ShowExitDialog();
                }));

                if (App.hiderun == true && App.autoact == true)
                {
                    int tipShowMilliseconds = 0;
                    string tipTitle = (string)this.Resources["notifyIconTitle"];
                    string tipContent = (string)this.Resources["notify_Disconnect_to_server_exit"]; //提示无法连接服务器退出
                    WinForms.ToolTipIcon tipType = WinForms.ToolTipIcon.None;
                    if (notifyIcon != null) notifyIcon.ShowBalloonTip(tipShowMilliseconds, tipTitle, tipContent, tipType);
                    Exit_Button_Click(null, null);//退出
                }
            }

            // 检查更新（GitHub Releases）
            actbtn.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (currentView == MainView) CheckUpdateAsync();
            }));
        }

        private void CheckWindowsCore()
        {
            if (SystemEdition.ToLower().IndexOf("core") == -1)
            {
                upgradefullbtn.IsEnabled = false;
                upgradefullbtn.Visibility = Visibility.Collapsed;
            }
            else
            {
                upgradefullbtn.IsEnabled = true;
                upgradefullbtn.Visibility = Visibility.Visible;
            }
        }

        private void CheckWindows24H2()
        {
            if (version.Build < 26100)
            {
                rebootlessupdatebtn.IsEnabled = false;
                rebootlessupdatebtn.Visibility = Visibility.Collapsed;
            }
            else
            {
                rebootlessupdatebtn.IsEnabled = true;
                rebootlessupdatebtn.Visibility = Visibility.Visible;
            }
        }

        private void Activate_Button_Click(object sender, RoutedEventArgs e)
        {
            Thread actthread = new Thread(RunActWithUI);
            actthread.Start();
        }

        private void installbtn_Click(object sender, RoutedEventArgs e)
        {
            Thread installthread = new Thread(RunInstallWithUI);
            installthread.Start();
        }

        private void upgradefullbtn_Click(object sender, RoutedEventArgs e)
        {
            DialogOptions options = new DialogOptions();
            options.Title = (string)this.Resources["UpgradeFullVersionWindowsTitle"];
            options.Message = (string)this.Resources["UpgradeFullVersionWindowsText"];
            options.PrimaryText = (string)this.Resources["OK"];
            options.PrimaryAction = delegate
            {
                Thread upgradethread = new Thread(RunUpgradeFullVersion);
                upgradethread.Start();
            };
            options.CloseText = (string)this.Resources["Cancel"];
            ShowDialog(options);
        }

        #region 热补丁（Rebootless Update）权益

        // 开启权益 = 把下面这三个值都写成 DWORD 1；恢复默认 = 把这三个值删掉（保留键本身，
        // 因为 PolicyManager 那个键下面还挂着别的策略，不能整键删）。
        private const string HotpatchEnvKey = @"SOFTWARE\Microsoft\Windows\Hotpatch\Environment";
        private const string HotpatchPolicyKey = @"SOFTWARE\Microsoft\PolicyManager\current\device\Update";
        private const string AllowRebootlessUpdates = "AllowRebootlessUpdates";
        private const string AllowRebootlessUpdatesProviderSet = "AllowRebootlessUpdates_ProviderSet";

        /// <summary>
        /// 打开 HKLM 的 64 位视图（避免 32 位进程被 WOW64 重定向到 WOW6432Node）。
        /// </summary>
        private static RegistryKey OpenLocalMachine64()
        {
            return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        }

        /// <summary>
        /// 是否已开启热补丁权益：三个值必须都存在且为 1。
        /// </summary>
        private static bool IsRebootlessUpdateEnabled()
        {
            try
            {
                using (RegistryKey hklm = OpenLocalMachine64())
                {
                    return ReadDword(hklm, HotpatchEnvKey, AllowRebootlessUpdates) == 1
                        && ReadDword(hklm, HotpatchPolicyKey, AllowRebootlessUpdatesProviderSet) == 1
                        && ReadDword(hklm, HotpatchPolicyKey, AllowRebootlessUpdates) == 1;
                }
            }
            catch (Exception e)
            {
                ConsoleLog("IsRebootlessUpdateEnabled failed: " + e.Message);
                return false;
            }
        }

        private static int? ReadDword(RegistryKey baseKey, string subKey, string name)
        {
            using (RegistryKey key = baseKey.OpenSubKey(subKey))
            {
                if (key == null)
                {
                    return null;
                }
                return key.GetValue(name) as int?; // REG_DWORD 装箱出来就是 int，其它类型自然得到 null
            }
        }

        /// <summary>
        /// 开启（true）或恢复默认（false）热补丁权益。失败时直接抛出，由调用方提示用户。
        /// </summary>
        private static void SetRebootlessUpdateEnabled(bool enabled)
        {
            using (RegistryKey hklm = OpenLocalMachine64())
            {
                if (enabled)
                {
                    WriteDword(hklm, HotpatchEnvKey, AllowRebootlessUpdates, 1);
                    WriteDword(hklm, HotpatchPolicyKey, AllowRebootlessUpdatesProviderSet, 1);
                    WriteDword(hklm, HotpatchPolicyKey, AllowRebootlessUpdates, 1);
                }
                else
                {
                    DeleteDword(hklm, HotpatchEnvKey, AllowRebootlessUpdates);
                    DeleteDword(hklm, HotpatchPolicyKey, AllowRebootlessUpdatesProviderSet);
                    DeleteDword(hklm, HotpatchPolicyKey, AllowRebootlessUpdates);
                }
            }
        }

        private static void WriteDword(RegistryKey baseKey, string subKey, string name, int value)
        {
            using (RegistryKey key = baseKey.CreateSubKey(subKey))
            {
                if (key == null)
                {
                    throw new Exception("Cannot create registry key: " + subKey);
                }
                key.SetValue(name, value, RegistryValueKind.DWord);
            }
        }

        private static void DeleteDword(RegistryKey baseKey, string subKey, string name)
        {
            using (RegistryKey key = baseKey.OpenSubKey(subKey, true))
            {
                if (key != null)
                {
                    key.DeleteValue(name, false); // 值本来就没有 = 已经是默认状态，不算失败
                }
            }
        }

        // 热补丁对话框的文案（由 RefreshRebootlessUpdateDialog 按当前语言和注册表状态生成）
        private string rebootlessDialogStatusText = null;
        private string rebootlessDialogDescription = null;
        private string rebootlessDialogPrimaryText = null;

        private void rebootlessupdatebtn_Click(object sender, RoutedEventArgs e)
        {
            RefreshRebootlessUpdateDialog(); // 每次打开都重新检测一次注册表
            if (rebootlessDialogStatusText == null || rebootlessDialogDescription == null || rebootlessDialogPrimaryText == null)
            {
                return;
            }

            DialogOptions options = new DialogOptions();
            options.Title = (string)this.Resources["RebootlessUpdateTitle"];
            options.Message = rebootlessDialogStatusText + "\r\n" + rebootlessDialogDescription;
            options.PrimaryText = rebootlessDialogPrimaryText;
            options.PrimaryAction = RebootlessUpdate_PrimaryAction;
            options.CloseText = (string)this.Resources["Cancel"];
            ShowDialog(options);
        }

        /// <summary>
        /// 拼“当前状态：XXX”这行文字。语言资源还没载入时返回 null。
        /// </summary>
        private string GetRebootlessUpdateStatusText(bool enabled)
        {
            string format = this.Resources["RebootlessUpdateStatus"] as string;
            string status = this.Resources[enabled ? "RebootlessUpdateStatusEnabled" : "RebootlessUpdateStatusDefault"] as string;

            return format == null || status == null ? null : string.Format(format, status);
        }

        /// <summary>
        /// 按注册表里的实际状态刷新热补丁对话框的文案。
        /// 打开对话框之前、执行操作之后、以及切换语言（LoadLang）之后都需要调用。
        /// </summary>
        private void RefreshRebootlessUpdateDialog()
        {
            if (DialogTitleText == null)
            {
                return; // InitializeComponent() 之前
            }

            bool enabled = IsRebootlessUpdateEnabled();

            rebootlessDialogStatusText = GetRebootlessUpdateStatusText(enabled);
            rebootlessDialogDescription = this.Resources["RebootlessUpdateText"] as string;
            // 已开启 -> 主按钮是“恢复默认”；未开启 -> 主按钮是“开启权益”
            rebootlessDialogPrimaryText = this.Resources[enabled ? "RebootlessUpdateRestoreBtn" : "RebootlessUpdateEnableBtn"] as string;
        }

        /// <summary>
        /// 对话框主按钮：它是个开关，已开启就恢复默认，未开启就开启。
        /// </summary>
        private void RebootlessUpdate_PrimaryAction()
        {
            bool enable = !IsRebootlessUpdateEnabled();

            try
            {
                SetRebootlessUpdateEnabled(enable);
                ConsoleLog("Rebootless update entitlement set to: " + enable.ToString());
            }
            catch (Exception ex)
            {
                // 最常见的就是没以管理员身份运行，写 HKLM 会被拒
                ConsoleLog("Failed to set rebootless update entitlement: " + ex.Message);
                RefreshRebootlessUpdateDialog();
                ShowRebootlessUpdateResult((string)this.Resources["ErrorTitle"],
                    (string)this.Resources["RebootlessUpdateFailed"] + "\r\n" + (string)this.Resources["SysMsg"] + "\r\n" + ex.Message);
                return;
            }

            RefreshRebootlessUpdateDialog(); // 状态变了，下次打开要显示新的
            ShowRebootlessUpdateResult((string)this.Resources["CompleteTitle"],
                GetRebootlessUpdateStatusText(IsRebootlessUpdateEnabled()));
        }

        /// <summary>
        /// 复用通用的“标题 + 正文 + 好”对话框来回报操作结果。
        /// </summary>
        private void ShowRebootlessUpdateResult(string title, string text)
        {
            // 等当前对话框关闭、点击事件处理完再弹结果
            this.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                ShowMessageDialog(title, text);
            }));
        }

        #endregion

        private string GetHttpWebRequest(string url, int timeout = 10000, int retry = 2)
        {
            string outex = "UnknowError";
            for (int i = 0; i < retry; i++) // 默认重试2次
            {
                ConsoleLog("GetHttpWebRequest Try: " + i.ToString());
                try
                {
                    Uri uri = new Uri(url);
                    HttpWebRequest myReq = (HttpWebRequest)WebRequest.Create(uri);
                    myReq.UserAgent = "User-Agent:Mozilla/4.0 (compatible; MSIE 6.0; Windows NT 5.2; .NET CLR 1.0.3705";
                    myReq.Accept = "*/*";
                    myReq.KeepAlive = true;
                    myReq.Headers.Add("Accept-Language", "zh-cn,en-us;q=0.5");
                    myReq.Timeout = timeout; // 默认10s超时
                    HttpWebResponse result = null;
                    string strHTML = null;
                    result = (HttpWebResponse)myReq.GetResponse();
                    Stream receviceStream = result.GetResponseStream();
                    StreamReader readerOfStream = new StreamReader(receviceStream, System.Text.Encoding.GetEncoding("utf-8"));
                    strHTML = readerOfStream.ReadToEnd();
                    readerOfStream.Close();
                    receviceStream.Close();
                    result.Close();
                    return strHTML;
                }
                catch (WebException ex)
                {
                    outex = ex.Message;
                    ConsoleLog("GetHttpWebRequest Exception: " + ex.Message);
                    if (ex.Status == WebExceptionStatus.Timeout) // 超时重试
                    {
                        continue;
                    }
                    throw new Exception(ex.Message); // 其他错误抛出
                }
            }
            throw new Exception(outex);
        }

        private void Exit_Button_Click(object sender, EventArgs e)
        {
            DelectTempFile();
            if (notifyIcon != null) notifyIcon.Visible = false;
            System.Windows.Application.Current.Shutdown();
        }

        /// <summary>
        /// 在 UI 线程上一次性收集运行参数，使 RunAct / RunInstall 无需再访问控件。
        /// </summary>
        private LicenseTaskOptions GetLicenseTaskOptions()
        {
            LicenseTaskOptions options = null;
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                string edition = null;
                object selected = this.SystemEditionText.SelectedItem;
                if (selected != null && selected.GetType() == typeof(Frequency))
                {
                    edition = ((Frequency)selected).DisplayOS;
                }
                if (edition == null)
                {
                    edition = this.SystemEditionText.Text;
                }

                options = new LicenseTaskOptions
                {
                    IsAuto = is_auto,
                    SystemEdition = edition,
                    ManualKey = this.SystemEditionTextInput.Text
                };
            }));
            return options;
        }

        /// <summary>
        /// 把执行结果的错误代码翻译成当前语言的提示文本。
        /// </summary>
        private string GetErrorMessage(LicenseTaskResult result)
        {
            string msg = this.Resources["ErrorMsg" + result.Code] as string ?? "Unknow Error!";
            if (result.SystemMessage != null)
            {
                msg += "\r\n" + (string)this.Resources["SysMsg"] + "\r\n" + result.SystemMessage;
            }
            return msg;
        }

        /// <summary>
        /// 呈现 RunAct / RunInstall 的执行结果：关闭进度对话框并弹出结果对话框。
        /// </summary>
        private void ShowTaskResult(LicenseTaskResult result, string busyLangKey, string doneLangKey, bool notifyWhenHideRun)
        {
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                HideDialog();

                string tipContent;
                if (result.Succeeded == false)
                {
                    tipContent = GetErrorMessage(result);
                    ShowMessageDialog((string)this.Resources["ErrorTitle"],
                        tipContent + "\r\n" + (string)this.Resources["ErrorCode"] + result.Code); //错误代码 如：错误信息\r\nCode：000
                }
                else
                {
                    tipContent = (string)this.Resources[doneLangKey];
                    DialogOptions options = new DialogOptions();
                    options.Title = (string)this.Resources["CompleteTitle"]; //完成标题
                    options.Message = tipContent;
                    options.PrimaryText = (string)this.Resources["DonateBtn"];
                    options.PrimaryKeepsOpen = true; // 和原版一致：点捐赠只打开网页，不关闭对话框
                    options.PrimaryAction = OpenDonatePage;
                    options.CloseText = (string)this.Resources["Refuse"];
                    ShowDialog(options);
                }

                if (notifyWhenHideRun == true && App.hiderun == true && App.autoact == true)
                {
                    int tipShowMilliseconds = 0;
                    string tipTitle = (string)this.Resources["notifyIconTitle"];
                    WinForms.ToolTipIcon tipType = WinForms.ToolTipIcon.None;
                    notifyIcon.ShowBalloonTip(tipShowMilliseconds, tipTitle, tipContent, tipType);
                    Exit_Button_Click(null, null);
                }
            }));
        }

        /// <summary>
        /// installbtn 的线程入口：只负责 UI 交互，实际逻辑见 RunInstall。
        /// </summary>
        private void RunInstallWithUI()
        {
            LicenseTaskOptions options = GetLicenseTaskOptions();

            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                lastProgressText = (string)this.Resources["RunInstall_Converting"]; //提示转换中
                ShowLoadingDialog(lastProgressText);
            }));

            LicenseTaskResult result = RunInstall(options, ReportInstallProgress);

            ShowTaskResult(result, "RunInstall_Converting", "DonateTextConverted", false); //完成转换内容
        }

        /// <summary>进度对话框上当前显示的文字（供托盘气泡复用）。</summary>
        private string lastProgressText = "";

        /// <summary>
        /// RunInstall 的进度回调：更新进度对话框上的提示文字。
        /// </summary>
        private void ReportInstallProgress(string langKey)
        {
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                lastProgressText = (string)this.Resources[langKey];
                UpdateLoadingDialogText(lastProgressText);
            }));
        }

        /// <summary>
        /// 安装（转换）产品密钥。不涉及任何 UI 操作，可在任意线程调用。
        /// </summary>
        public LicenseTaskResult RunInstall(LicenseTaskOptions options, Action<string> onProgress = null)
        {
            ExportTempFile();
            //释放文件
            try
            {
                Wow64EnableWow64FsRedirection(false);//关闭文件重定向

                string key = "00000-00000-00000-00000-00000";
                string sku = "0";

                if (options.IsAuto == true)
                {
                    string system = options.SystemEdition;

                    onProgress?.Invoke("RunInstall_Getting_Key"); //提示正在获取密钥

                    //获取密钥和SKU
                    try
                    {

                        string json;
                        try
                        {
                            json = GetHttpWebRequest(MainServerDomain + "/api/digital?list=0&ver=4"); // 主要服务器
                        }
                        catch (Exception e)
                        {
                            ConsoleLog("MainServer:" + MainServerDomain + " is not working.");
                            ConsoleLog("Error Message:" + e.Message);
                            ConsoleLog("Ready to use BackupServer:" + BackupServerDomain);
                            json = GetHttpWebRequest(BackupServerDomain + "/api/digital?list=0&ver=4"); // 备用服务器
                        }
                        JObject jsonobj = JObject.Parse(json);
                        ositems = (JArray)jsonobj["OS"];
                        key = jsonobj[system]["key"].ToString();
                        sku = jsonobj[system]["sku"].ToString();
                        ConsoleLog("Edition:" + system + "\r\nKEY:" + key + "\r\nSKU:" + sku);

                    }
                    catch
                    {
                        // 激活Windows10需要网络获取产品密钥
                        return new LicenseTaskResult("-0");
                    }
                }
                else
                {

                    //手动密钥

                    key = options.ManualKey;

                }

                onProgress?.Invoke("RunInstall_Uninstalling_old_Key"); //提示正在卸载旧密钥

                //卸载
                string runend = RunSlmgr("-upk").Trim();
                ConsoleLog(runend);
                if (runend.EndsWith("successfully.") == false && runend.EndsWith("not found.") == false)
                {
                    // 无法卸载旧密钥
                    return new LicenseTaskResult("-1");
                }

                onProgress?.Invoke("RunInstall_Installing_Key"); //提示正在安装密钥

                //安装数字权利升级密钥
                if (RunSlmgr("-ipk " + key).Trim().EndsWith("successfully.") == false)
                {
                    // 无法安装密钥，可能没有选择或输入正确的版本
                    return new LicenseTaskResult("-2");
                }

                return new LicenseTaskResult("200");
            }
            finally
            {
                DelectTempFile();
                //清理文件
            }
        }

        private void RunUpgradeFullVersion()
        {
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                lastProgressText = (string)this.Resources["RunUpgradeFullVersion_Upgrading"]; //提示升级中
                ShowLoadingDialog(lastProgressText);
            }));
            RunCMD(@"sc start sppsvc");
            RunCMD(@"sc start wuauserv");
            RunCLI("ChangePK.exe", ".", "/ProductKey VK7JG-NPHTM-C97JM-9MPGT-3V66T"); // Pro
            RunCLI("ChangePK.exe", ".", "/ProductKey 2B87N-8KFHP-DKV6R-Y2C8J-PKCKT"); // Pro N
            RunCLI("ChangePK.exe", ".", "/ProductKey W269N-WFGWX-YVC9B-4J6C9-T83GX"); // KMS Pro
            RunCLI("ChangePK.exe", ".", "/ProductKey MH37W-N47XK-V7XM9-C7227-GCQG9"); // KMS Pro N
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                HideDialog();
            }));
        }

        private void ShowBallSameDig()
        {
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                if (App.hiderun == true && App.autoact == true)
                {
                    int tipShowMilliseconds = 0;
                    string tipTitle = (string)this.Resources["notifyIconTitle"];
                    string tipContent = lastProgressText;
                    WinForms.ToolTipIcon tipType = WinForms.ToolTipIcon.None;
                    if (notifyIcon != null) notifyIcon.ShowBalloonTip(tipShowMilliseconds, tipTitle, tipContent, tipType);
                }
            }));
        }

        /// <summary>
        /// actbtn / 自动激活的线程入口：只负责 UI 交互，实际逻辑见 RunAct。
        /// </summary>
        private void RunActWithUI()
        {
            LicenseTaskOptions options = GetLicenseTaskOptions();

            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                lastProgressText = (string)this.Resources["RunAct_Activating"]; //提示激活中
                ShowLoadingDialog(lastProgressText);
                ShowBallSameDig();
            }));

            LicenseTaskResult result = RunAct(options, ReportActProgress);

            //即将激活内容 / 完成激活内容
            string doneLangKey = result.WillActivateLater ? "DonateTextWillActivated" : "DonateTextActivated";
            ShowTaskResult(result, "RunAct_Activating", doneLangKey, true);
        }

        /// <summary>
        /// RunAct 的进度回调：更新进度对话框上的提示文字，并同步气泡提示。
        /// </summary>
        private void ReportActProgress(string langKey)
        {
            actbtn.Dispatcher.Invoke(new Action(() =>
            {
                lastProgressText = (string)this.Resources[langKey];
                UpdateLoadingDialogText(lastProgressText);
                ShowBallSameDig();
            }));
        }

        /// <summary>
        /// 激活（获取数字权利）。不涉及任何 UI 操作，可在任意线程调用。
        /// </summary>
        public LicenseTaskResult RunAct(LicenseTaskOptions options, Action<string> onProgress = null)
        {
            ExportTempFile();
            //释放文件
            try
            {
                Wow64EnableWow64FsRedirection(false);//关闭文件重定向

                string key = "00000-00000-00000-00000-00000";
                string sku = "0";
                string mode = "1"; //1：普通（SYS、SKU、KEY完全）；2.需要获取SKU（SYS、KEY）；3.手动输入KEY；4.普通OfflineKMS（SYS、SKU、KEY完全）

                if (options.IsAuto == true)
                {

                    string system = options.SystemEdition;

                    onProgress?.Invoke("RunAct_Getting_Key"); //提示正在获取密钥

                    //获取密钥和SKU
                    try
                    {

                        string json;
                        try
                        {
                            json = GetHttpWebRequest(MainServerDomain + "/api/digital?list=0&ver=4"); // 主要服务器
                        }
                        catch (Exception e)
                        {
                            ConsoleLog("MainServer:" + MainServerDomain + " is not working.");
                            ConsoleLog("Error Message:" + e.Message);
                            ConsoleLog("Ready to use BackupServer:" + BackupServerDomain);
                            json = GetHttpWebRequest(BackupServerDomain + "/api/digital?list=0&ver=4"); // 备用服务器
                        }
                        JObject jsonobj = JObject.Parse(json);
                        ositems = (JArray)jsonobj["OS"];
                        key = jsonobj[system]["key"].ToString();
                        sku = jsonobj[system]["sku"].ToString();
                        ConsoleLog("Edition:" + system + "\r\nKEY:" + key + "\r\nSKU:" + sku);

                        // 当前选择的版本
                        ConsoleLog("Selected OS: " + system);

                        if (sku == "unknow")
                        {
                            mode = "2";
                        }

                        if (system.ToUpper().StartsWith("(Offline-KMS)".ToUpper()))
                        {
                            ConsoleLog("Switch Mode Offline-KMS");
                            mode = "4";
                        }

                    }
                    catch
                    {
                        // 激活Windows10需要网络获取产品密钥
                        return new LicenseTaskResult("-0");
                    }

                }
                else
                {

                    key = options.ManualKey;
                    mode = "3";
                    sku = "unknow";

                }

                onProgress?.Invoke("RunAct_Uninstalling_old_Key"); //提示正在卸载旧密钥

                //卸载
                string runend = RunSlmgr("-upk").Trim();
                ConsoleLog(runend);
                if (runend.EndsWith("successfully.") == false && runend.EndsWith("not found.") == false)
                {
                    // 无法卸载旧密钥
                    return new LicenseTaskResult("-1");
                }

                RunSlmgr("-ckms").Trim();

                if (mode == "4")
                {
                    //长期KMS
                    RunCMD(@"sc stop sppsvc");

                    RunCMD(@"del /F /Q %systemroot%\system32\spp\store\2.0\tokens.dat");
                    RunCMD(@"del /F /Q %systemroot%\system32\spp\store\2.0\data.dat");
                    RunCMD(@"del /F /Q %systemroot%\system32\spp\store\2.0\cache\cache.dat");

                    RunCMD(@"sc start sppsvc");
                }

                if (sku == "unknow")//if (mode == "2" || mode == "3") //获取SKU
                {

                    onProgress?.Invoke("RunAct_Getting_edition_code_Exp"); // "Getting edition code (Experimental)";

                    //安装转换密钥
                    runend = RunSlmgr("-ipk " + key);
                    ConsoleLog("slmgr -ipk " + key);
                    ConsoleLog(runend);
                    if (runend.Trim().EndsWith("successfully.") == false)
                    {
                        // 无法安装密钥，可能没有选择或输入正确的版本
                        return new LicenseTaskResult("-1.1");
                    }

                    Thread.Sleep(6000); //等待6秒，确保SKU生效
                    sku = GetSKU(); //获取SKU
                    if (sku == "Error")
                    {
                        // 无法获取版本代号
                        return new LicenseTaskResult("-1.2");
                    }

                    onProgress?.Invoke("RunAct_Uninstalling_old_Key_Exp"); //提示正在卸载旧密钥（实验性）

                    runend = RunSlmgr("-upk").Trim();
                    ConsoleLog(runend);
                    if (runend.EndsWith("successfully.") || runend.EndsWith("not found."))
                    {
                        onProgress?.Invoke("RunAct_Prepare_for_the_next_step_Exp"); // "Prepare for the next step (Experimental)";
                    }
                }

                onProgress?.Invoke("RunAct_Installing_Key"); //提示正在安装密钥

                //安装数字权利升级密钥
                runend = RunSlmgr("-ipk " + key);
                ConsoleLog("slmgr -ipk " + key);
                ConsoleLog(runend);
                if (runend.Trim().EndsWith("successfully.") == false)
                {
                    // 无法安装密钥，可能没有选择或输入正确的版本
                    return new LicenseTaskResult("-2");
                }

                onProgress?.Invoke("RunAct_Getting_free_upgrade_permissions"); // "Getting free upgrade permissions";

                string ticket = null;

                try
                {
                    RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\ProductOptions", true);
                    var packageFamilyName = registryKey.GetValue("OSProductPfn").ToString();
                    try
                    {
                        if (mode == "4")
                        {
                            //长期KMS
                            ticket = GetHttpWebRequest(StaticServerDomain + "/Tickets/KMS.xml");
                        }
                        else
                        {
                            ticket = GetHttpWebRequest(StaticServerDomain + "/Tickets/" + packageFamilyName + ".xml");
                        }
                    }
                    catch (Exception e)
                    {
                        ConsoleLog("StaticServer:" + StaticServerDomain + " is not working.");
                        ConsoleLog("Error Message:" + e.Message);
                    }
                }
                catch (Exception e)
                {
                    ConsoleLog("Get PackageFamilyName failed.");
                    ConsoleLog("Error Message:" + e.Message);
                }

                File.WriteAllText(tempfile + "GenuineTicketvNext.xml", ticket, Encoding.UTF8);
                ConsoleLog("进入下一步（CUR：VNEXT）");

                var hasvNextTicket = File.Exists(tempfile + "GenuineTicketvNext.xml");

                if (hasvNextTicket == false)
                {
                    // 执行超时，可能没有选择正确或输入的版本
                    return new LicenseTaskResult("-3");
                }

                onProgress?.Invoke("RunAct_Getting_digital_license"); // "Getting digital license";

                RunCMD(@"sc start wuauserv");
                RunCMD(@"sc start clipsvc");

                RunCMD(@"clipup -v -o -altto " + tempfile);
                RunCMD(@"clipup -v -o -altto " + tempfile.TrimEnd('\\')); // 旧版本系统的 ClipUp 路径不能带最后的反斜杠
                if (version.Build > 20348)
                {
                    File.WriteAllText(tempfile + "GenuineTicketvNext.xml", ticket, Encoding.UTF8);
                    RunCLI(tempfile + "ClipUp.exe", ".", "-v -o -altto " + tempfile); // 固定版本解决 22H2 后 ARM64 许可证接收问题
                    RunCLI(tempfile + "ClipUp.exe", ".", "-v -o -altto " + tempfile.TrimEnd('\\'));
                }

                string systemTicketFile = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) + "\\Microsoft\\Windows\\ClipSVC\\GenuineTicket\\GenuineTicket.xml";
                if (mode != "4")
                {
                    File.WriteAllText(systemTicketFile, ticket, Encoding.UTF8);
                    RunCLI("ChangePK.exe", ".", "/ProductKey " + key);
                }

                onProgress?.Invoke("RunAct_Activating"); // 提示激活中

                int try_max_count = 30;
                for (int i = 0; i < try_max_count + 1; i++)
                {
                    if (!File.Exists(tempfile + "GenuineTicketvNext.xml"))
                    {
                        break;
                    }
                    Thread.Sleep(1000);
                    ConsoleLog($"应用许可证 重试 {i}/{try_max_count}");
                }

                runend = RunSlmgr("-ato").Trim();

                ConsoleLog(runend);

                var xprrunend = RunSlmgr("-xpr").Trim();
                var activated = (xprrunend.Contains("activated") || xprrunend.Contains("activation will expire"));

                ConsoleLog(xprrunend);

                if (mode != "4" && File.Exists(systemTicketFile))
                {
                    File.Delete(systemTicketFile); // 删除残留
                }

                if (runend.EndsWith("successfully.") || activated || runend.Contains("0xC004C003") || runend.Contains("0x803FA067")) // Error 0xC004C003: The activation server determined that the specified product key is blocked. 是因为未连接激活服务器，下次连接时会自动激活。
                {
                    // 未连接激活服务器时，下次连接时会自动激活
                    return new LicenseTaskResult("200") { WillActivateLater = (runend.Contains("0xC004C003") || runend.Contains("0x803FA067")) };
                }

                // 激活失败
                return new LicenseTaskResult("-4", runend);
            }
            finally
            {
                DelectTempFile();
                //清理文件
            }
        }

        public static string RunCLI(string path, string wdPath, string var = "")
        {
            ConsoleLog(path + " " + var);
            Wow64EnableWow64FsRedirection(false);//关闭文件重定向
            //执行命令行函数
            try
            {
                System.Diagnostics.Process myProcess = new System.Diagnostics.Process();
                myProcess.StartInfo.FileName = path;//要执行的程序名称 
                myProcess.StartInfo.UseShellExecute = false;
                myProcess.StartInfo.RedirectStandardInput = true;//可能接受来自调用程序的输入信息 
                myProcess.StartInfo.RedirectStandardOutput = true;//由调用程序获取输出信息 
                myProcess.StartInfo.CreateNoWindow = true;//不显示程序窗口 
                myProcess.StartInfo.Arguments = var;
                myProcess.StartInfo.WorkingDirectory = wdPath;
                myProcess.Start();
                myProcess.WaitForExit(120 * 1000);
                StreamReader myStreamReader = myProcess.StandardOutput;
                string myString = myStreamReader.ReadToEnd();
                myProcess.Close();
                ConsoleLog(myString.Trim());
                ConsoleLog("执行完毕");
                return myString.Trim();
            }
            catch
            {
                return "Error";
            }
        }

        public static string RunCMD(string var)
        {
            ConsoleLog(var);
            Wow64EnableWow64FsRedirection(false); //关闭文件重定向
            //执行命令行函数
            try
            {
                System.Diagnostics.Process myProcess = new System.Diagnostics.Process();
                myProcess.StartInfo.FileName = "cmd.exe";//要执行的程序名称 
                myProcess.StartInfo.UseShellExecute = false;
                myProcess.StartInfo.RedirectStandardInput = true;//可能接受来自调用程序的输入信息 
                myProcess.StartInfo.RedirectStandardOutput = true;//由调用程序获取输出信息 
                myProcess.StartInfo.CreateNoWindow = true;//不显示程序窗口 
                myProcess.StartInfo.Arguments = "/c chcp 437 > nul && cmd /c \"" + var + "\"";
                myProcess.Start();
                myProcess.WaitForExit(60 * 1000);
                System.IO.StreamReader myStreamReader = myProcess.StandardOutput;
                string myString = myStreamReader.ReadToEnd();
                myProcess.Close();
                ConsoleLog(myString.Trim());
                return myString.Trim();
            }
            catch
            {
                return "Error";
            }
        }

        /// <summary>
        /// 执行 slmgr 命令。使用进程内的 C# 复刻实现
        /// （CMWTAT_DIGITAL.LibSofwareLicenseManager.SofwareLicenseManager），
        /// 不再依赖系统的 VBScript 宿主，也不再需要 slmgr.vbs 文件。
        /// </summary>
        public static string RunSlmgr(string var = "")
        {
            ConsoleLog("Slmgr " + var);
            try
            {
                string myString = CMWTAT_DIGITAL.LibSofwareLicenseManager.SofwareLicenseManager.Run(var);
                ConsoleLog(myString);
                return myString;
            }
            catch (Exception SlmgrExc)
            {
                ConsoleLog("Slmgr has Exception: " + SlmgrExc.Message);
                return "Error";
            }
        }

        public static string GetSKU()
        {
            ConsoleLog("Geting SKU");
            Wow64EnableWow64FsRedirection(false);//关闭文件重定向
            //执行命令行函数
            try
            {
                System.Diagnostics.Process myProcess = new System.Diagnostics.Process();
                myProcess.StartInfo.FileName = "cmd.exe";//要执行的程序名称 
                myProcess.StartInfo.UseShellExecute = false;
                myProcess.StartInfo.RedirectStandardOutput = true;
                myProcess.StartInfo.CreateNoWindow = true;
                myProcess.StartInfo.Arguments = "/c wmic os get OperatingSystemSKU";
                myProcess.StartInfo.StandardOutputEncoding = Encoding.UTF8;
                myProcess.Start();
                myProcess.WaitForExit(60 * 1000);
                System.IO.StreamReader myStreamReader = myProcess.StandardOutput;
                string myString = myStreamReader.ReadToEnd();
                myProcess.Close();
                myString = Regex.Replace(myString, @"[^0-9]+", "");
                ConsoleLog("Get SKU:\"" + myString.Trim() + "\"");
                return myString.Trim(); //只保留数字SKU
            }
            catch
            {
                return "Error";
            }
        }

        /// <summary>
        /// 标题栏捐赠按钮：和对话框里的“捐赠”按钮走同一套逻辑。
        /// </summary>
        private void donateSwitchBtn_Click(object sender, RoutedEventArgs e)
        {
            OpenDonatePage();
        }

        /// <summary>
        /// 打开捐赠页面。
        /// </summary>
        private static void OpenDonatePage()
        {
            OpenUrl(AppConfig.DonateUrl); // 打开捐赠页
        }

        private static void OpenUrl(string url)
        {
            try
            {
                if (!string.IsNullOrEmpty(url)) System.Diagnostics.Process.Start(url);
            }
            catch (Exception e)
            {
                ConsoleLog("OpenUrl failed: " + e.Message);
            }
        }

        string last_key = "";

        private void SystemEditionTextInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (SystemEditionTextInput.Text != last_key)
            {
                string temp = SystemEditionTextInput.Text;
                temp = Regex.Replace(temp, @"[^a-zA-Z0-9]+", "");//XAML禁用输入法，并替换可能粘贴进的意外字符
                temp = Regex.Replace(temp, @"([a-zA-Z0-9]{5}(?!$))", "$1-");
                SystemEditionTextInput.Text = temp.ToUpper();
                last_key = SystemEditionTextInput.Text;
                SystemEditionTextInput.SelectionStart = SystemEditionTextInput.Text.Length;
            }
            UpdateInputMatch(); // 更新按钮启用状态
        }

        /// <summary>  
        /// 验证产品密钥字符串是否匹配正则表达式描述的规则并更新按钮状态（如果自动模式则启用按钮）
        /// </summary>  
        private void UpdateInputMatch()
        {
            //防止初始化前访问null出错
            try
            {
                if (actbtn != null)
                {
                    string pattern = @"^[a-zA-Z0-9]{5}-[a-zA-Z0-9]{5}-[a-zA-Z0-9]{5}-[a-zA-Z0-9]{5}-[a-zA-Z0-9]{5}$";
                    if (is_auto == false)
                    {
                        if (CMWTAT_DIGITAL.Domain.IsSN.IsMatch((SystemEditionTextInput.Text ?? "").ToString(), pattern))
                        {
                            actbtn.IsEnabled = true;
                            installbtn.IsEnabled = true;
                        }
                        else
                        {
                            actbtn.IsEnabled = false;
                            installbtn.IsEnabled = false;
                        }
                    }
                    else
                    {
                        actbtn.IsEnabled = true;
                        installbtn.IsEnabled = true;
                    }
                }
            }
            catch { }
        }

        private void A_RadioButton_Checked(object sender, RoutedEventArgs e)
        {
            SystemEditionTextLabel.Visibility = Visibility.Visible;      // “选择目标 SKU”
            SystemEditionTextInputLabel.Visibility = Visibility.Collapsed;
            SystemEditionText.Visibility = Visibility.Visible;
            SystemEditionTextInput.Visibility = Visibility.Collapsed;
            is_auto = true;
            UpdateInputMatch(); // 更新按钮启用状态
        }

        private void M_RadioButton_Checked(object sender, RoutedEventArgs e)
        {
            SystemEditionTextLabel.Visibility = Visibility.Collapsed;
            SystemEditionTextInputLabel.Visibility = Visibility.Visible; // “输入目标 SKU 序列号”
            SystemEditionText.Visibility = Visibility.Collapsed;
            SystemEditionTextInput.Visibility = Visibility.Visible;
            is_auto = false;
            UpdateInputMatch(); // 更新按钮启用状态
        }

        /// <summary>
        /// 取托盘图标（直接读 &lt;Resource&gt; 里的 CMWTAT.ico）。
        /// </summary>
        private static System.Drawing.Icon LoadAppIcon()
        {
            System.Windows.Resources.StreamResourceInfo info =
                System.Windows.Application.GetResourceStream(new Uri("CMWTAT.ico", UriKind.Relative));

            using (Stream s = info.Stream)
            {
                return new System.Drawing.Icon(s);
            }
        }
    }
}
