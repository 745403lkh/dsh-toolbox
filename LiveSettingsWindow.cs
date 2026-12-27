using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DshExternalTools;

namespace WpfShell
{
    public sealed class LiveSettingsWindow : Window
    {
        private readonly StackPanel rows = new();
        private readonly TextBlock status = new() { Margin = new Thickness(0,8,0,12), TextWrapping = TextWrapping.Wrap };
        private readonly Button reload = new();
        private readonly ListBox groups = new() { Width = 175, Margin = new Thickness(0,0,14,0) };
        private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private string instance;
        private static string T(string zh, string en) => L.IsEnglish ? en : zh;

        public LiveSettingsWindow()
        {
            Title = T("DSH 在线设置", "DSH live settings");
            Width = 990; Height = 670; MinWidth = 700; MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "PageBrush");
            SetResourceReference(ForegroundProperty, "InkBrush");
            Resources[typeof(Button)] = FindResource("ActionStyle");
            var layout = new DockPanel { Margin = new Thickness(20) };
            reload.Content = T("刷新设置", "Reload settings");
            reload.HorizontalAlignment = HorizontalAlignment.Right;
            reload.Click += async delegate { await Reload(); };
            var header = new DockPanel();
            DockPanel.SetDock(reload, Dock.Right);
            header.Children.Add(reload);
            header.Children.Add(new TextBlock { Text = Title, FontSize = 21, FontWeight = FontWeights.SemiBold });
            DockPanel.SetDock(header, Dock.Top);
            DockPanel.SetDock(status, Dock.Top);
            layout.Children.Add(header);
            layout.Children.Add(status);
            layout.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("WorkspaceControls.xaml", UriKind.Relative) });
            DockPanel.SetDock(groups, Dock.Left);
            layout.Children.Add(groups);
            scroll.Content = rows;
            layout.Children.Add(scroll);
            groups.SelectionChanged += delegate
            {
                if (groups.SelectedItem is not string group) return;
                foreach (FrameworkElement item in rows.Children)
                    item.Visibility = Equals(item.Tag,group) ? Visibility.Visible : Visibility.Collapsed;
                scroll.ScrollToTop();
                Motion.Enter(rows, 4);
            };
            groups.Visibility = Visibility.Collapsed;
            Content = layout;
            Motion.Dialog(this);
            Loaded += async delegate { await Reload(); };
        }

        private async Task Reload()
        {
            var selected = groups.SelectedItem;
            groups.Items.Clear();
            groups.Visibility = Visibility.Collapsed;
            rows.Children.Clear();
            reload.IsEnabled = false;
            status.Text = T("正在读取当前桥接实例…", "Reading connected host…");
            try
            {
                var response = await BridgeService.Client.SettingsAsync(new { action = "list" });
                if (response.GetProperty("protocol").GetInt32() != 1) throw new InvalidOperationException(T("未知设置协议", "Unsupported settings protocol"));
                instance = response.GetProperty("instance").GetString();
                string section = null;
                foreach (var field in response.GetProperty("fields").EnumerateArray())
                {
                    string ns = field.GetProperty("ns").GetString();
                    var path = field.GetProperty("path").EnumerateArray().Select(v => v.GetString()).ToArray();
                    string group = ns switch
                    {
                        "agent-default-model" => T("默认模型", "Default model"),
                        "llm-deepseek" => T("DeepSeek 接口与超时", "DeepSeek endpoint and timeouts"),
                        "permission" => T("新会话默认权限", "Default permission preset"),
                        "mcp-manager" => "MCP · " + path[1] + " · " + field.GetProperty("state").GetString(),
                        _ => ns
                    };
                    if (group != section)
                    {
                        if (!groups.Items.Contains(group)) groups.Items.Add(group);
                        rows.Children.Add(new TextBlock { Tag = group, Text = group, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,12,0,8) });
                        section = group;
                    }
                    AddField(field, ns, path);
                    ((FrameworkElement)rows.Children[rows.Children.Count-1]).Tag = group;
                }
                if (groups.Items.Count > 0)
                {
                    groups.Visibility = Visibility.Visible;
                    groups.SelectedItem = selected != null && groups.Items.Contains(selected) ? selected : groups.Items[0];
                }
                status.Text = rows.Children.Count == 0 ? T("未找到支持的设置。", "No supported settings.") :
                    T("修改当前桥接连接的 DSH。每次应用一个字段，刷新会丢弃其他未保存的输入。", "Changes target the connected DSH. Apply one field at a time. Refresh discards other unsaved edits.");
            }
            catch (Exception error) { status.Text = T("请确认 DSH 和配套桥接已启动。", "Start DSH and its matching bridge. ") + error.Message; }
            finally { reload.IsEnabled = true; }
        }

        private void AddField(JsonElement field, string ns, string[] path)
        {
            string type = field.GetProperty("type").GetString();
            string current = field.GetProperty("current").ToString();
            string inherited = field.GetProperty("inherited").ToString();
            bool overridden = field.GetProperty("overridden").GetBoolean();
            int revision = field.GetProperty("revision").GetInt32();
            string label = path[^1];
            string caption = L.IsEnglish ? label : label switch
            {
                "model" => "模型", "provider" => "提供商", "reasoningEffort" => "推理强度", "baseURL" => "API 地址",
                "thinking" => "思考模式", "maxTokens" => "最大输出 Token", "streamIdleTimeoutMs" => "流空闲超时 (ms)",
                "filesApiTimeoutMs" => "文件接口超时 (ms)", "defaultPreset" => "权限预设", "enabled" => "启用",
                "startupTimeoutMs" => "启动超时 (ms)", "toolCallTimeoutMs" => "调用超时 (ms)", _ => label
            };
            var row = new StackPanel();
            row.Children.Add(new TextBlock { Width = 164, Text = caption, ToolTip = ns + "." + string.Join(".",path), VerticalAlignment = VerticalAlignment.Center });
            var buttons = new WrapPanel();

            FrameworkElement editor;
            Func<object> read;
            if (type.Contains('|') || type == "boolean")
            {
                string[] options = type == "boolean" ? new[]{"True","False"} : type.Split('|');
                var select = new ComboBox { ItemsSource = options, SelectedItem = current, VerticalContentAlignment = VerticalAlignment.Center };
                editor = select;
                read = () => type == "boolean" ? bool.Parse((string)select.SelectedItem) : select.SelectedItem;
            }
            else
            {
                var input = new TextBox { Text = current, Padding = new Thickness(6,4,6,4) };
                editor = input;
                read = () => type == "number" ? long.Parse(input.Text) : input.Text.Trim();
            }
            editor.ToolTip = (overridden ? T("用户覆盖", "User override") : T("继承配置", "Inherited")) + " · " + inherited;
            row.Children.Add(editor);
            void ActionButton(string text, string action, bool enabled = true)
            {
                var button = new Button { Content = text, IsEnabled = enabled, Height = 32, Margin = new Thickness(6,0,0,0), Padding = new Thickness(8,2,8,2) };
                button.Click += async delegate
                {
                    try
                    {
                        object value = action == "set" ? read() : null;
                        string effect = action switch { "set" => current + " → " + value, "reset" => current + " → " + inherited, _ => text };
                        if (label == "baseURL") effect += T("\n后续 API 请求可能向新地址发送凭据。请确认地址可信。", "\nFuture requests may send credentials to the new endpoint. Verify it first.");
                        if (ns == "permission") effect += T("\n权限预设影响沙箱和审批。完全访问可能不再询问授权。", "\nPresets affect sandboxing and approvals. Full access may run without prompts.");
                        if (ns == "mcp-manager") effect += T("\n此操作可能启动已配置的服务。", "\nThis may start the configured service.");
                        if (MessageBox.Show(this, ns + " · " + string.Join(".", path) + "\n" + effect, text,
                            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                        rows.IsEnabled = reload.IsEnabled = false;
                        var result = await BridgeService.Client.SettingsAsync(new { action, instance, ns, path, revision, value });
                        if (action == "probe")
                            status.Text = result.GetProperty("connected").GetBoolean() ? T("连接成功", "Connected") : T("连接失败", "Connection failed");
                        else await Reload();
                    }
                    catch (Exception ex) { status.Text = ex.Message; }
                    finally { rows.IsEnabled = reload.IsEnabled = true; }
                };
                buttons.Children.Add(button);
            }
            ActionButton(T("应用","Apply"), "set");
            ActionButton(T("还原","Reset"), "reset", overridden);
            if (ns == "mcp-manager" && label == "enabled")
            {
                ActionButton(T("测试","Test"), "probe");
                ActionButton(T("重启","Restart"), "restart");
            }
            editor.Height = 32;
            editor.Margin = new Thickness(0,6,0,6);
            var footer = new WrapPanel();
            var source = new TextBlock { Text = overridden ? T("已自定义", "Overridden") : T("继承默认值", "Inherited"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0), ToolTip = inherited };
            source.SetResourceReference(TextBlock.ForegroundProperty, overridden ? "AccentInkBrush" : "MutedBrush");
            footer.Children.Add(source);
            footer.Children.Add(buttons);
            row.Children.Add(footer);
            rows.Children.Add(PageFactory.Card(row));
        }
    }
}
