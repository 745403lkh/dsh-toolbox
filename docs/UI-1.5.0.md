# DSH 工具箱 1.5.0 · 界面指南

本文记录 1.5.0 开发阶段的界面。功能已纳入 [1.5.2 正式版](RELEASE-1.5.2.md)，当前配套桥接为 1.5.3。截图来自隔离的示例配置。新用户默认使用蓝鲸娘，已有主题偏好保留。

| 入口 | 使用方式 |
| --- | --- |
| 导航 | 搜索框旁的菜单按钮切换图标栏。Ctrl+K 查找功能，Esc 从工具页返回。 |
| 设置 | 外观、DSH、通知、语言与关于分组展示。点击主题样卡直接切换。 |
| 插件 | Ctrl+F 聚焦搜索，F5 刷新。宽窗口右侧显示所选插件及依赖，窄窗口可双击打开详情。批量更新在更多菜单内。 |
| 会话 | 宽窗口并列展示工作区、会话、最近消息。按 Enter 预览与导出。双栏整理模式支持跨栏拖动，按住 Ctrl 复制。拖动分隔线调整比例，双击均分。 |
| 工作区 | 切换列表或卡片，在卡片获得键盘焦点后按 F2 重命名或 Delete 发起删除确认。 |
| 备份 | 新建备份、时间线、配置历史分别显示。打开时间线预览备份差异。 |
| 诊断 | 按错误、警告排序，卡片右侧进入处理工具。底部展开完整文本报告。 |
| 日志 | Ctrl+F 搜索。自动滚动开启时每三秒检查文件变更。关闭高亮后可跨行选取文本。 |
| 悬浮窗 | 内容、外观与实时预览、快捷键分区。右键会话正文折叠工具参数和结果。 |
| Web | 工具箱可管理直接启动的服务进程。终端模式仍由用户控制。只识别日志中不带凭据和查询参数的本地地址。 |
| 在线设置 | 按类别选择受支持的字段。单项显示配置来源，悬停查看继承值。 |

![插件详情](ui-whale-plugin.png)
![会话阅读](ui-whale-sessionedit.png)
![工作区](ui-dark-workspaces.png)
![诊断](ui-whale-diagnose-small.png)
![外观](ui-dark-settings.png)

## 1.5.4 待发布交互补充

- 会话编辑的归档状态下拉框支持「全部会话 / 未归档 / 已归档」，与标题、ID 和日期筛选组合；阅读和双栏整理模式共用筛选，已归档项显示主题强调色标记。
- 工作区打开时先读取会话时间再按所选顺序呈现；卡片悬停及有效拖放目标使用主题强调色，点击和拖动不播放卡片位移动画。
- 首页常用工具可自定义，顶部桥接状态使用矢量下拉图标；HUD 用 Enter 排队、Ctrl+Enter 或「发送」按钮补充正在运行的任务。

*1.5.4 pending:* archive filtering works in reading and organize views; workspace cards remain stationary with theme-aware highlights; quick access is customizable and HUD supports steering. The screenshots above remain from the 1.5.0 development stage.

## 验证范围

使用隔离配置对五套主题、中英文和不同尺寸进行 WPF 离屏渲染，抽查截图并触发阅读与整理切换、备份时间线和导航折叠。125%、150%、200% 仅模拟部分页面的位图输出，未验证实机跨屏切换。真实 DSH 的 Web 进程、在线写入及悬浮窗消息流仍需联调。部分系统对话框、日期控件沿用 Windows 外观。

## English

The new sidebar button toggles compact navigation. Ctrl+K opens commands. Use Ctrl+F on supported pages, F5 on Plugins and Enter on a selected session. Switch from reading to Organize to drag sessions across workspaces. Review backups under Timeline. Turn off log highlighting to select plain text. The features shown here were incorporated into the [1.5.2 stable release](RELEASE-1.5.2.md), and the current release uses bridge 1.5.3. Screenshots show test data.
