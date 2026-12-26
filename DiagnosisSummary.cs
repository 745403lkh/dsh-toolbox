using System.Linq;
using System.Collections.Generic;
using DshExternalTools;

namespace WpfShell
{
    public sealed class DiagnosisSummary
    {
        public int Errors { get; }
        public int Warnings { get; }
        public string[] Routes { get; }

        public DiagnosisSummary(IEnumerable<DiagItem> items)
        {
            var issues = items.Where(i => i.Level == "ERROR" || i.Level == "WARN")
                .OrderBy(i => i.Level == "ERROR" ? 0 : 1).ToList();
            Errors = issues.Count(i => i.Level == "ERROR");
            Warnings = issues.Count - Errors;
            Routes = issues.Select(i => i.Title switch
            {
                "profile/package.json" or "dsh.profile.bundles" or "核心 bundle" => "backup",
                "缺失插件" or "重复 bundle" => "plugin",
                "安全模式" or "cordis.patch.yml" => "safety",
                "node_modules" or "依赖未安装" or "pnpm-lock.yaml" => "repair",
                _ => i.Title?.Contains("日志") == true ? "log" : null
            }).Where(id => id != null).Distinct().ToArray();
        }
    }
}
