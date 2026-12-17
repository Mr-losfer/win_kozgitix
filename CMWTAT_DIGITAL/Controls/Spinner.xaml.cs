using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace CMWTAT_DIGITAL.Controls
{
    /// <summary>极简圆环加载动画：灰色底环 + 蓝色弧线匀速旋转。</summary>
    public partial class Spinner : UserControl
    {
        private Storyboard spinStoryboard = null;

        public Spinner()
        {
            InitializeComponent();
            Loaded += Spinner_Loaded;
            Unloaded += Spinner_Unloaded;
        }

        private void Spinner_Loaded(object sender, RoutedEventArgs e)
        {
            if (spinStoryboard != null)
            {
                spinStoryboard.Stop(this);
            }

            DoubleAnimation animation = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(900)));
            animation.RepeatBehavior = RepeatBehavior.Forever;

            spinStoryboard = new Storyboard();
            spinStoryboard.Children.Add(animation);
            Storyboard.SetTarget(animation, Arc);
            Storyboard.SetTargetProperty(animation, new PropertyPath("(UIElement.RenderTransform).(RotateTransform.Angle)"));
            spinStoryboard.Begin(this, true);
        }

        private void Spinner_Unloaded(object sender, RoutedEventArgs e)
        {
            if (spinStoryboard != null)
            {
                spinStoryboard.Stop(this);
                spinStoryboard = null;
            }
        }
    }
}
