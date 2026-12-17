using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CMWTAT_DIGITAL
{
    /// <summary>
    /// 统一对话框层：纯白卡片 + 1px 描边，无阴影。替代原来的 iNKORE ContentDialog，
    /// 支持 标题 / 正文 / 加载动画 / 进度条 / 主按钮·次按钮·关闭按钮。
    /// </summary>
    public partial class MainWindow
    {
        private class DialogOptions
        {
            public string Title;
            public string Message;
            public string PrimaryText;
            public Action PrimaryAction;
            /// <summary>true 时点击主按钮不关闭对话框（如"捐赠"只打开网页、更新按钮切换为进度态）。</summary>
            public bool PrimaryKeepsOpen;
            public string SecondaryText;
            public Action SecondaryAction;
            public string CloseText;
            public Action CloseAction;
            public bool ShowSpinner;
            public string ProgressText;
        }

        private Action dialogPrimaryAction;
        private Action dialogSecondaryAction;
        private Action dialogCloseAction;
        private bool dialogPrimaryKeepsOpen;

        /// <summary>按 key 取当前语言文本（找不到时依次回退到 fallback / key 本身）。</summary>
        private string GetRes(string key, string fallback = null)
        {
            string value = this.TryFindResource(key) as string;
            if (!string.IsNullOrEmpty(value)) return value;
            return fallback ?? key;
        }

        /// <summary>显示（或替换）对话框。对话框只属于主界面流程，其他页面调用会被忽略。</summary>
        private void ShowDialog(DialogOptions options)
        {
            if (options == null) return;
            if (currentView != MainView) return;

            dialogPrimaryAction = options.PrimaryAction;
            dialogSecondaryAction = options.SecondaryAction;
            dialogCloseAction = options.CloseAction;
            dialogPrimaryKeepsOpen = options.PrimaryKeepsOpen;

            bool hasTitle = !string.IsNullOrEmpty(options.Title);
            DialogTitleText.Text = options.Title ?? "";
            DialogTitleText.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;

            bool hasMessage = !string.IsNullOrEmpty(options.Message);
            DialogMessageText.Text = options.Message ?? "";
            DialogMessageScroll.Visibility = hasMessage ? Visibility.Visible : Visibility.Collapsed;
            DialogMessageScroll.Margin = new Thickness(0, hasTitle ? 10 : 0, 0, 0);

            bool hasSpinner = options.ShowSpinner;
            bool hasProgressText = !string.IsNullOrEmpty(options.ProgressText);
            DialogProgressPanel.Visibility = (hasSpinner || hasProgressText) ? Visibility.Visible : Visibility.Collapsed;
            if (hasSpinner || hasProgressText)
            {
                DialogSpinner.Visibility = hasSpinner ? Visibility.Visible : Visibility.Collapsed;
                DialogProgressBar.Visibility = Visibility.Collapsed;
                DialogProgressText.Text = options.ProgressText ?? "";
                DialogProgressText.Visibility = hasProgressText ? Visibility.Visible : Visibility.Collapsed;
                DialogProgressText.Margin = new Thickness(0, hasSpinner ? 12 : 2, 0, 0);
            }

            ApplyDialogButton(DialogPrimaryBtn, options.PrimaryText);
            ApplyDialogButton(DialogSecondaryBtn, options.SecondaryText);
            ApplyDialogButton(DialogCloseBtn, options.CloseText);

            bool hasButtons = !string.IsNullOrEmpty(options.PrimaryText)
                || !string.IsNullOrEmpty(options.SecondaryText)
                || !string.IsNullOrEmpty(options.CloseText);
            DialogButtonsPanel.Visibility = hasButtons ? Visibility.Visible : Visibility.Collapsed;

            bool wasVisible = DialogOverlay.Visibility == Visibility.Visible;
            DialogOverlay.Visibility = Visibility.Visible;
            if (!wasVisible) AnimateDialogIn();
        }

        private void ApplyDialogButton(Button button, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                button.Visibility = Visibility.Collapsed;
                button.IsEnabled = false;
            }
            else
            {
                button.Content = text;
                button.Visibility = Visibility.Visible;
                button.IsEnabled = true;
            }
        }

        private void AnimateDialogIn()
        {
            CubicEase ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;

            DialogOverlay.Opacity = 0;
            DialogOverlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));

            DialogCardTranslate.Y = 8;
            DialogCardTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        }

        private void HideDialog()
        {
            if (DialogOverlay == null || DialogOverlay.Visibility != Visibility.Visible) return;
            DialogOverlay.BeginAnimation(UIElement.OpacityProperty, null);
            DialogCardTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            DialogOverlay.Visibility = Visibility.Collapsed;
        }

        private void DialogPrimaryBtn_Click(object sender, RoutedEventArgs e)
        {
            Action action = dialogPrimaryAction;
            if (!dialogPrimaryKeepsOpen) HideDialog();
            if (action != null) action();
        }

        private void DialogSecondaryBtn_Click(object sender, RoutedEventArgs e)
        {
            Action action = dialogSecondaryAction;
            HideDialog();
            if (action != null) action();
        }

        private void DialogCloseBtn_Click(object sender, RoutedEventArgs e)
        {
            Action action = dialogCloseAction;
            HideDialog();
            if (action != null) action();
        }

        // ------------------------------------------------------------------
        // 常用对话框封装
        // ------------------------------------------------------------------

        /// <summary>标题 + 正文 + “好”按钮。</summary>
        private void ShowMessageDialog(string title, string message)
        {
            DialogOptions options = new DialogOptions();
            options.Title = title;
            options.Message = message;
            options.CloseText = GetRes("OK", "OK");
            ShowDialog(options);
        }

        /// <summary>加载中对话框：圆环动画 + 状态文字，无按钮。</summary>
        private void ShowLoadingDialog(string text)
        {
            DialogOptions options = new DialogOptions();
            options.ShowSpinner = true;
            options.ProgressText = text ?? "";
            ShowDialog(options);
        }

        /// <summary>更新加载中对话框的状态文字（不影响其他对话框）。</summary>
        private void UpdateLoadingDialogText(string text)
        {
            if (DialogOverlay == null || DialogOverlay.Visibility != Visibility.Visible) return;
            if (DialogProgressPanel.Visibility != Visibility.Visible) return;
            DialogProgressText.Text = text ?? "";
            DialogProgressText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>连接服务器失败时的退出对话框。</summary>
        private void ShowExitDialog()
        {
            DialogOptions options = new DialogOptions();
            options.Title = GetRes("ErrorTitle", "Error");
            options.Message = GetRes("Disconnect_to_server_exit", "Unable to connect to server.");
            options.CloseText = GetRes("Exit", "Exit");
            options.CloseAction = delegate { Exit_Button_Click(null, null); };
            ShowDialog(options);
        }

        /// <summary>把当前可见对话框切换成进度模式（隐藏正文与按钮，显示进度条/圆环）。</summary>
        private void EnterDialogProgressMode(bool spinner, int percent, string text)
        {
            if (DialogOverlay.Visibility != Visibility.Visible) return;

            DialogMessageScroll.Visibility = Visibility.Collapsed;
            DialogProgressPanel.Visibility = Visibility.Visible;
            DialogButtonsPanel.Visibility = Visibility.Collapsed;
            SetDialogProgress(spinner, percent, text);
        }

        /// <summary>更新进度显示。percent 取 0-100（&lt;0 按 0 处理）。</summary>
        private void SetDialogProgress(bool spinner, int percent, string text)
        {
            DialogSpinner.Visibility = spinner ? Visibility.Visible : Visibility.Collapsed;
            DialogProgressBar.Visibility = spinner ? Visibility.Collapsed : Visibility.Visible;
            if (!spinner)
            {
                int value = percent < 0 ? 0 : (percent > 100 ? 100 : percent);
                DialogProgressBar.IsIndeterminate = false;
                DialogProgressBar.Value = value;
            }
            DialogProgressText.Text = text ?? "";
            DialogProgressText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            DialogProgressText.Margin = new Thickness(0, spinner ? 12 : 2, 0, 0);
        }
    }
}
