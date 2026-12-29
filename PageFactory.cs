using System;
using System.Windows;
using System.Windows.Controls;
using static WpfShell.PageControls;

namespace WpfShell
{
    internal static class PageFactory
    {
        public static FrameworkElement Create(string id, DesktopController controller, Action refresh, out string title, bool? workspace = null, SessionLink link = null)
        {
            switch (id)
            {
                case "plugin": title = T("插件控制", "Plugin Control"); return PluginPage.Create(controller, refresh);
                case "safety": title = T("安全模式", "Safe Mode"); return SafetyPage.Create(controller, refresh);
                case "backup": title = T("备份恢复", "Backup & Restore"); return BackupPage.Create(controller, refresh);
                case "web": title = T("Web 端 DSH", "Web DSH"); return WebPage.Create(controller, refresh);
                case "diagnose": title = T("一键诊断", "Quick Diagnosis"); return DiagnosePage.Create(controller, refresh);
                case "log": title = T("日志分析", "Log Analysis"); return LogPage.Create(controller, refresh);
                case "repair": title = T("修复工具", "Repair Tools"); return RepairPage.Create(controller, refresh);
                case "sessionedit": title = T("会话编辑", "Session Editor"); return SessionEditPage.Create(controller, refresh, workspace, link);
                case "install": title = T("重装 DSH", "Reinstall DSH"); return ReinstallPage.Create(controller, refresh);
                case "hud": title = T("悬浮窗 HUD", "Floating HUD"); return HudPage.Create(controller.Store?.ProfileDir ?? BridgeInstaller.DefaultProfile, refresh);
                case "about": title = T("关于", "About"); return AboutPage.Create();
                default: title = T("工具箱", "Toolbox"); return new StackPanel();
            }
        }
    }
}
