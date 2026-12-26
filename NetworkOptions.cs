using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Net.Sockets;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    // Edit only single-line, unambiguous routing keys. Never display the rest of a .env file.
    public sealed class NetworkOptions
    {
        public static readonly string[] Names = { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "DEEPSEEK_BASE_URL", "DEEPSEEK_SEARCH_BASE_URL" };
        private readonly string path;
        private readonly byte[] original;
        private readonly string source;
        private readonly bool bom;
        private static string T(string zh, string en) => L.IsEnglish ? en : zh;
        public NetworkOptions(string home)
        {
            path = Path.Combine(home, ".env");
            original = File.Exists(path) ? File.ReadAllBytes(path) : null;
            bom = original != null && original.AsSpan().StartsWith(Encoding.UTF8.Preamble);
            source = original == null ? "" : new UTF8Encoding(false,true).GetString(original).TrimStart('\uFEFF');
            if (source.Contains('\0') || Regex.IsMatch(source, @"(?m)^[ \t]*(?:export\s+)?\w+[ \t]*=[ \t]*(?:'[^'\r\n]*|""[^""\r\n]*|`[^`\r\n]*)\r?$"))
                throw new InvalidDataException(T("检测到多行或不支持的环境配置，请用文本编辑器查看。", "Multiline or unsupported .env. Use a text editor."));
        }

        private Match Locate(string key)
        {
            if (!Names.Contains(key)) throw new InvalidDataException("Unknown setting");
            var found = Regex.Matches(source, @"(?im)^[ \t]*(?:export[ \t]+)?" + key + @"[ \t]*=[ \t]*(?<value>[^#\r\n]*)(?<note>#[^\r\n]*)?");
            if (found.Count > 1) throw new InvalidDataException(T("存在重复设置，未修改。", "Duplicate entries. No changes made."));
            return found.Count == 0 ? Match.Empty : found[0];
        }

        public string Read(string key)
        {
            string raw = Locate(key).Groups["value"].Value.Trim();
            if (raw.Length > 1 && (raw[0] == '"' || raw[0] == '\'') && raw[^1] == raw[0]) raw = raw[1..^1];
            Validate(key, raw);
            return raw;
        }

        private static void Validate(string key, string value)
        {
            if (value.Length == 0) return;
            if (key == "NO_PROXY" && Regex.IsMatch(value, @"^[a-zA-Z0-9*.,:\[\]/_-]+$")) return;
            if (key != "NO_PROXY" && !value.Any(char.IsWhiteSpace) && value.IndexOfAny(new[]{'\'','"','#','$','\\'}) < 0 &&
                Uri.TryCreate(value, UriKind.Absolute, out var url) && !string.IsNullOrEmpty(url.Host) &&
                url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0 &&
                (url.Scheme == "https" || (url.Scheme == "http" && (!key.StartsWith("DEEPSEEK_") || url.IsLoopback)))) return;
            throw new InvalidDataException(T("仅支持不含凭据的 HTTP(S) 代理、HTTPS 接口或本机接口。NO_PROXY 请用逗号分隔。", "Use a credential-free HTTP(S) proxy, HTTPS or localhost endpoint, or comma-separated NO_PROXY list."));
        }

        public void Write(string key, string value)
        {
            Read(key);
            Validate(key, value);
            var hit = Locate(key);
            string eol = source.Contains("\r\n") ? "\r\n" : "\n";
            string line = value.Length == 0 ? "" : key + "=" + value;
            string next = hit.Success ? source.Remove(hit.Index, hit.Length).Insert(hit.Index,
                line + (hit.Groups["note"].Success ? " " + hit.Groups["note"].Value : "")) :
                line.Length == 0 ? source : source + (source.Length == 0 || source.EndsWith('\n') ? "" : eol) + line + eol;
            if (source == next) return;
            if (ManifestStore.DshProcessCount() != 0) throw new IOException(T("请先关闭 DSH。", "Close DSH first."));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, next, new UTF8Encoding(bom));
                if (original == null) File.Move(temp,path);
                else
                {
                    using var guard = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete);
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || !File.ReadAllBytes(path).SequenceEqual(original))
                        throw new IOException(T("配置发生变化，请刷新。", "Settings changed. Reload first."));
                    File.Replace(temp,path,path + ".toolbox-backup");
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static void ShowEditor(Window owner)
        {
            string home = DshEnvironment.HomeDir;
            var dialog = new Window { Owner = owner, Title = T("DSH 网络设置", "DSH network settings"), Width = 550,
                SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            Theme.StyleDialog(dialog);
            var panel = new StackPanel { Margin = new Thickness(18) };
            dialog.Content = panel;
            panel.Children.Add(new TextBlock { Text = Path.Combine(home,".env") + "\n" +
                T("进程环境变量优先。更改会影响请求和凭据发送到的地址，请确认目标可信。退出 DSH 后保存。", "Process environment takes priority. Changes may redirect requests and credentials. Verify the destination and close DSH before saving."), TextWrapping = TextWrapping.Wrap });
            var keys = new ComboBox { ItemsSource = Names, Margin = new Thickness(0,12,0,8), Height = 30 };
            var input = new TextBox { Padding = new Thickness(6) };
            var status = new TextBlock { Margin = new Thickness(0,8,0,8), TextWrapping = TextWrapping.Wrap };
            var tools = new WrapPanel();
            panel.Children.Add(keys); panel.Children.Add(input); panel.Children.Add(status); panel.Children.Add(tools);
            NetworkOptions settings = null;
            Button Add(string text)
            {
                var button = new Button { Content = text, Padding = new Thickness(10,5,10,5), Margin = new Thickness(0,0,8,0) };
                tools.Children.Add(button);
                return button;
            }
            var save = Add(T("保存","Save"));
            var reset = Add(T("移除此项","Remove override"));
            var test = Add(T("测试 TCP 连接","Test TCP connection"));
            void Load()
            {
                input.Clear();
                try
                {
                    settings = new NetworkOptions(home);
                    string key = (string)keys.SelectedItem;
                    input.Text = settings.Read(key);
                    status.Text = Environment.GetEnvironmentVariable(key) != null ? T("当前进程已提供此变量，文件设置可能不生效。","Process variable present. File may be overridden.") :
                        input.Text.Length == 0 ? T("未在此文件设置。","Not set in this file.") : T("来源为 DSH 主目录 .env","Source: DSH home .env");
                    save.IsEnabled = reset.IsEnabled = true;
                    test.IsEnabled = key != "NO_PROXY";
                }
                catch (Exception ex) { status.Text = ex.Message; save.IsEnabled = reset.IsEnabled = test.IsEnabled = false; }
            }
            void Apply(string value)
            {
                string key = (string)keys.SelectedItem;
                if (MessageBox.Show(dialog, key + " → " + (value.Length == 0 ? T("移除", "Remove") : value) + "\n" +
                    T("若已有文件，将保留一份 .env.toolbox-backup。", "An existing file will be backed up as .env.toolbox-backup."),
                    dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try { settings.Write(key,value); Load(); }
                catch (Exception ex) { status.Text = ex.Message; }
            }
            keys.SelectionChanged += delegate { Load(); };
            save.Click += delegate { Apply(input.Text.Trim()); };
            reset.Click += delegate { Apply(""); };
            test.Click += async delegate
            {
                try
                {
                    Validate((string)keys.SelectedItem, input.Text);
                    var uri = new Uri(input.Text, UriKind.Absolute);
                    keys.IsEnabled = tools.IsEnabled = input.IsEnabled = false;
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    using var tcp = new TcpClient();
                    await tcp.ConnectAsync(uri.Host, uri.Port, timeout.Token);
                    status.Text = T("TCP 端口可连接，未测试认证。", "TCP connected. Authentication not tested.");
                }
                catch (Exception ex) { status.Text = ex.Message; }
                finally { keys.IsEnabled = tools.IsEnabled = input.IsEnabled = true; }
            };
            keys.SelectedIndex = 0;
            dialog.ShowDialog();
        }
    }
}
