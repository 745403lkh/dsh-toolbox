using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    internal static class MotionSettings
    {
        internal static FrameworkElement Create(Action changed, bool? english = null)
        {
            var host = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            bool useEnglish = english ?? L.IsEnglish;
            string T(string zh, string en) => useEnglish ? en : zh;
            void Save(MotionPreferences options)
            {
                DisplayOptions.Effects = options;
                if (Application.Current.MainWindow is MainWindow main) DisplayOptions.Save(main);
                changed();
            }
            void Render()
            {
                host.Children.Clear();
                var value = DisplayOptions.Effects;
                host.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
                var heading = new StackPanel();
                heading.Children.Add(new TextBlock { Text = T("界面动效", "Interface motion"), FontSize = 15,
                    FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 10) });
                var choices = new UniformGrid { Rows = 1, Height = 34 };
                var tray = new Border { Child = choices, Padding = new Thickness(3) };
                tray.SetResourceReference(Border.BackgroundProperty, "RowSelection");
                tray.SetResourceReference(Border.CornerRadiusProperty, "ModuleRadius");
                heading.Children.Add(tray);
                host.Children.Add(heading);
                var details = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                host.Children.Add(details);
                var speed = new Slider { Minimum = .5, Maximum = 1.5, Value = value.Speed,
                    TickFrequency = .1, IsSnapToTickEnabled = true, SmallChange = .1, VerticalAlignment = VerticalAlignment.Center };
                speed.SetResourceReference(FrameworkElement.StyleProperty, "MotionSpeed");
                string speedLabel = T("动画速度", "Speed");
                System.Windows.Automation.AutomationProperties.SetName(speed, speedLabel);
                var rate = new TextBlock { Width = 120, VerticalAlignment = VerticalAlignment.Center };
                var speedRow = new DockPanel { Height = 32 };
                speedRow.Children.Add(rate);
                speedRow.Children.Add(speed);
                details.Children.Add(speedRow);
                void Rate() => rate.Text = speedLabel + "  " + speed.Value.ToString("0.0") + "×";
                Rate();
                speed.ValueChanged += delegate { Rate(); Save(DisplayOptions.Effects with { Speed = speed.Value }); };

                CheckBox Option(string name, bool initial, Func<MotionPreferences, bool, MotionPreferences> update)
                {
                    var box = new CheckBox { Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap }, IsChecked = initial, Margin = new Thickness(0, 5, 0, 5) };
                    System.Windows.Automation.AutomationProperties.SetName(box, name);
                    box.SetResourceReference(FrameworkElement.StyleProperty, "MotionSwitch");
                    box.Click += delegate
                    {
                        Save(update(DisplayOptions.Effects, box.IsChecked == true));
                        if (Motion.Interactions && box.Template.FindName("Thumb", box) is Border thumb)
                            Motion.SlideFrom(thumb, new Vector(box.IsChecked == true ? -17 : 17, 0));
                    };
                    details.Children.Add(box);
                    return box;
                }
                Option(T("页面与弹窗过渡", "Page and dialog transitions"), value.Transitions, (p,b) => p with { Transitions = b });
                Option(T("按钮与卡片反馈", "Button and card feedback"), value.Interactions, (p,b) => p with { Interactions = b });
                var springs = Option(T("弹性回弹", "Spring motion"), value.Springs, (p,b) => p with { Springs = b });
                var decor = Option(T("主题装饰动画", "Theme decorations"), value.Decorations, (p,b) => p with { Decorations = b });
                var pause = Option(T("窗口在后台时暂停装饰", "Pause decorations in background"), value.PauseInBackground, (p,b) => p with { PauseInBackground = b });
                var automatic = Option(T("远程桌面或软件渲染时使用轻量模式", "Reduce effects on remote or software rendering"), value.Automatic, (p,b) => p with { Automatic = b });
                string[] labels = useEnglish ? new[] { "Off", "Light", "Standard", "Enhanced" }
                    : new[] { "关闭", "轻量", "标准", "增强" };
                var effective = PageControls.Hint("");
                void Sync()
                {
                    effective.Text = T("当前生效 · ", "Active · ") + labels[(int)Motion.Level] +
                        (Motion.Level == DisplayOptions.Effects.Level ? "" : Motion.Level == MotionLevel.Off
                            ? T("（Windows 动画或高对比度设置）", " (Windows animation or high contrast)")
                            : T("（远程桌面或软件渲染）", " (remote desktop or software rendering)"));
                    details.IsEnabled = DisplayOptions.Animate;
                    springs.IsEnabled = decor.IsEnabled = DisplayOptions.Effects.Level is MotionLevel.Standard or MotionLevel.Enhanced;
                    pause.IsEnabled = decor.IsEnabled && decor.IsChecked == true;
                }
                Sync();
                automatic.Click += delegate { Sync(); };
                decor.Click += delegate { Sync(); };
                foreach (MotionLevel level in Enum.GetValues<MotionLevel>())
                {
                    var option = new RadioButton { Content = labels[(int)level], IsChecked = value.Level == level };
                    option.SetResourceReference(FrameworkElement.StyleProperty, "MotionPreset");
                    option.Checked += delegate
                    {
                        Save(DisplayOptions.Effects with { Level = level });
                        Sync();
                        Motion.Reveal(effective);
                    };
                    choices.Children.Add(option);
                }
                var reset = new Button { Content = T("恢复动效默认值", "Reset motion"), Height = 28,
                    Padding = new Thickness(12, 0, 12, 0), HorizontalAlignment = HorizontalAlignment.Left };
                reset.SetResourceReference(FrameworkElement.StyleProperty, "ActionStyle");
                Motion.Attach(reset);
                reset.Click += delegate { Save(new MotionPreferences()); Render(); };
                host.Children.Add(effective);
                host.Children.Add(reset);
            }
            Render();
            return host;
        }
    }
}
