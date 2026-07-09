# WindowNotes — 窗口便签

为 Windows 用户的**任意窗口**添加一张**永远跟随该窗口**、置顶、可编辑、自动保存的便签条。

专为多开 **Claude Code / Codex 等 AI 命令行窗口**的场景设计:每个终端窗口都长得一样,开到第五个就忘了"这个窗口在干嘛"。WindowNotes 让你给每个窗口贴上自己的自定义描述,还能当作发给 AI 之前的**草稿暂存区**——而且 AI 自己也能读写这张便签(见下方 [AI 集成](#ai-集成claude-code--codex))。

> 🤖 本项目由 **vibe coding** 实现:从需求、代码、自动化测试到这份 README,全部由 AI(Claude Code)完成,人类只提需求和验收。

| 编辑模式(Markdown 原文) | 预览模式(点 `MD` 渲染) |
|---|---|
| ![编辑模式](docs/screenshot-edit.png) | ![Markdown 渲染](docs/screenshot-markdown.png) |

单文件 C# 程序,用 Windows 自带的 .NET Framework 编译,**零依赖**,常驻内存约 35–40MB。提供**安装版**(一键装好、开始菜单/桌面快捷方式、可在"添加/删除程序"卸载)和**便携版**(单 exe 双击即用)两种。

![安装界面](docs/screenshot-installer.png)

## 功能

- **绑定窗口**:按窗口句柄(HWND)绑定,多窗口各挂各的便签
- **跟随移动/缩放**:WinEvent 钩子实时跟随 + 轮询兜底;目标最小化/切虚拟桌面时隐藏,还原时重现
- **永远置顶**,且有三种显示模式(见下)避免多窗口时便签满屏乱飞
- **可编辑 + 自动保存**:修改约 0.7 秒后落盘;程序/电脑重启后自动重新贴回原窗口
- **Markdown 支持**:标题、粗体、斜体、行内代码、代码块、列表、引用、链接,一键切换编辑/预览
- **AI 可读写**:Claude Code / Codex 可通过 CLI 读到、更新自己窗口上的便签
- **轻量常驻**:托盘运行、全局热键、开机自启开关

## 下载与安装

到 [Releases](https://github.com/youdrew/WindowsNotes/releases) 页面下载,二选一:

- **安装版(推荐)**:下载 `WindowNotes-Setup.exe` 双击运行 → 选好选项点"安装"。会装到 `%LocalAppData%\Programs\WindowNotes`(无需管理员),创建开始菜单/桌面快捷方式,可选开机自启;以后在"设置 → 应用 → 已安装的应用"里能正常卸载。便签数据存于 `%AppData%\WindowNotes`,卸载时可选保留或删除。
- **便携版**:下载 `WindowNotes.exe`,双击即用,数据存在 exe 旁的 `data\` 文件夹,随身携带、免安装。

托盘出现黄色便签图标即表示已运行。重复启动不会多开:第二次启动会唤起"便签总览"面板。

> ⚠️ 因为程序未做代码签名,首次运行时 Windows SmartScreen 可能提示"已保护你的电脑",点**更多信息 → 仍要运行**即可;若启用了 Smart App Control,可能需要在下载后右键属性里勾选"解除锁定"。

### 自己构建

克隆仓库后:

```
build.cmd         生成便携版 WindowNotes.exe
build-setup.cmd   生成安装版 WindowNotes-Setup.exe(内嵌主程序)
```

用的是 Windows 自带的 .NET Framework 4.x 编译器,无需安装任何 SDK。

## 使用

| 操作 | 方式 |
|---|---|
| 给当前窗口贴便签 / 聚焦已有便签 | **Ctrl+Alt+N**(焦点在哪个窗口就贴哪个) |
| 从便签跳回目标窗口 | 便签里按 **Esc**,或再按一次 Ctrl+Alt+N |
| 便签总览(所有便签一览、跳转窗口) | **Ctrl+Alt+M**,或双击托盘图标 |
| Markdown 预览 / 回到编辑 | `MD` 按钮;双击预览区回到编辑 |
| 移动便签 | 拖标题栏(会记住相对目标窗口的位置) |
| 调整大小 | 拖边缘/角落 |
| 折叠成一条 | 双击标题栏,或 ▾ 按钮 |
| 复制全部内容 | ⧉ 按钮(草稿一键复制) |
| 切换显示模式 | 智/常/前 按钮 |
| 换颜色 / 删除 / 解除附着 | 右键标题栏,或 ≡ 按钮 |
| 隐藏便签(内容保留) | ✕ 按钮(热键唤回) |
| 开机自启 | 托盘右键 → 开机自启 |

### 三种显示模式

- **智(智能,默认)**:便签所在区域被其他窗口挡住时自动隐藏——窗口平铺时每张便签都可见,窗口叠放时只显示最上层的,不遮挡工作区
- **常(总是)**:目标窗口没最小化就一直显示
- **前(仅前台)**:只有目标窗口在前台时才显示,最不打扰

### 数据与恢复

每张便签一个 JSON 文件,存于 `data\` 目录。重启后按**进程名 + 窗口标题 + 窗口位置**评分自动重新附着;匹配不上的进入"未附着"状态,可在托盘菜单或总览里手动重新附着(3 秒内点击目标窗口即可)。

## AI 集成(Claude Code / Codex)

WindowNotes 提供了一个 AI 友好的 CLI:**AI 在终端里运行时,能自动定位"自己所在的窗口"**(沿父进程链向上找到终端宿主窗口,辅以控制台标题匹配),从而读写贴在这个窗口上的便签——用户看得见,AI 也看得见,一张便签变成人机共享的"窗口白板"。

```bash
WindowNotes.exe --cmd get              # 读取本窗口便签
WindowNotes.exe --cmd append "内容"    # 追加一行(推荐 AI 使用)
WindowNotes.exe --cmd set "整段内容"   # 整体覆写(先 get 后 set,别覆盖用户手写内容)
WindowNotes.exe --cmd resolve          # 调试:看看识别到了哪个窗口
```

### Claude Code:安装 skill

把 `skill/window-notes/` 拷到技能目录即可(按需修改其中的 EXE 路径):

```
xcopy /E /I skill\window-notes %USERPROFILE%\.claude\skills\window-notes
```

之后对 Claude 说"把当前进展记到便签上""看看这个窗口的便签"就会触发。

### Codex / 其他 CLI Agent:AGENTS.md 片段

在项目的 `AGENTS.md`(或等价的系统提示)里加一段:

```markdown
## 窗口便签
本终端窗口贴有一张 WindowNotes 便签,用户靠它识别窗口用途。
- 读取: "C:\path\to\WindowNotes.exe" --cmd get
- 追加备注: "C:\path\to\WindowNotes.exe" --cmd append "..."
- 修改前必须先读取,不要覆盖用户手写的内容。
```

### 为什么是 CLI + skill 而不是 MCP?

便签读写就两个动作,CLI 一行命令即达,skill 只是教会 AI 什么时候用;MCP 则要给每个 AI 会话多挂一个常驻 server 进程、走 JSON-RPC,收益为零。如果以后有"列出所有窗口便签、订阅变更"这类需求,再把这个 CLI 包一层 MCP server 也只是半小时的事。

## 配置

`data\config.json`(改完重启生效):

```json
{"HotkeyNote":"Ctrl+Alt+N","HotkeyOverview":"Ctrl+Alt+M","PollMs":120,"ScanMs":2000,"AutosaveMs":700,"Opacity":0.97}
```

热键支持 Ctrl/Alt/Shift/Win + 字母/数字/F1-F12。被占用时启动会有气泡提示。

## 命令行接口(完整)

```
WindowNotes.exe --cmd get                        读取本终端窗口的便签
WindowNotes.exe --cmd set <text...>              覆写本终端窗口的便签(没有则创建)
WindowNotes.exe --cmd append <text...>           向本终端窗口的便签追加一行
WindowNotes.exe --cmd resolve                    打印识别到的宿主窗口(hwnd/进程/标题)
WindowNotes.exe --cmd attach <hwnd>              给指定窗口贴便签
WindowNotes.exe --cmd gettext <hwnd>             读指定窗口的便签
WindowNotes.exe --cmd settext <hwnd> <text...>   写指定窗口的便签
WindowNotes.exe --cmd appendtext <hwnd> <text...> 向指定窗口的便签追加
WindowNotes.exe --cmd quit                       退出常驻实例
```

退出码:`0` 成功 · `2` 未运行 · `3` 参数错误 · `4` 无法定位宿主窗口。

## 自动化测试

```
powershell -ExecutionPolicy Bypass -File test\smoke.ps1           行为测试(18 项)
powershell -ExecutionPolicy Bypass -File test\installer-test.ps1  安装器测试(20 项)
```

- `smoke.ps1`:附着、跟随移动、编辑+持久化(含中文)、CLI 读写往返、最小化隐藏/还原、遮挡自动隐藏/移开重现、重启后自动重新附着并恢复内容。运行时会短暂弹出两个测试窗口。
- `installer-test.ps1`:静默安装 → 校验文件/快捷方式/注册表卸载项/开机自启/数据落到 %AppData% → 静默卸载 → 校验全部清理干净。安装到临时目录,测完自动还原。

> 若机器启用了 Smart App Control / WDAC,`smoke.ps1` 里临时编译的测试目标程序可能被系统拦截,脚本会自动识别并优雅跳过(不影响 WindowNotes 本身)。

## 已知限制

- **管理员权限的目标窗口**:普通权限下收不到其 WinEvent 事件,跟随退化为 120ms 轮询(功能正常,拖动时略有拖影);需要完全平滑可用管理员身份运行 WindowNotes
- **重启后的自动匹配是启发式的**:同程序多窗口、标题和位置都变过时可能配错,手动重新附着即可
- **AI 宿主窗口识别**:Windows Terminal 默认所有窗口共用一个进程,识别依赖"活动标签页标题 == 控制台标题";极端情况(本会话不是其窗口的活动标签)可能选错,可用 `--cmd resolve` 检查、或退回 `--cmd gettext <hwnd>` 显式指定
- Markdown 为轻量实现,不支持表格/图片/任务列表
- **未做代码签名**:首次运行可能被 SmartScreen / Smart App Control 拦一下(点"仍要运行"或右键属性"解除锁定");这是无签名软件的通病,与功能无关

## License

MIT
