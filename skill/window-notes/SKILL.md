---
name: window-notes
description: 读写贴在当前终端窗口上的 WindowNotes 浮动便签。当用户说"便签""窗口备注""记到便签上""看看便签""note this window",或希望给当前 Claude Code / Codex 窗口留下用途说明、暂存草稿时使用。
---

# WindowNotes 窗口便签

本机常驻小工具 WindowNotes 会给每个窗口贴一张置顶浮动便签,用户靠它区分多开的 AI 终端窗口。你(AI)可以读写"当前会话所在窗口"的那张便签,便签支持 Markdown 渲染。

EXE 路径:`D:\Project\WindowNotes\WindowNotes.exe`(如果不在此路径,先用 `where WindowNotes` 或询问用户)。

## 命令(Bash / PowerShell 均可,读取 stdout)

```
"D:\Project\WindowNotes\WindowNotes.exe" --cmd get              # 读取本窗口便签全文
"D:\Project\WindowNotes\WindowNotes.exe" --cmd append "一行内容"  # 追加一行(推荐)
"D:\Project\WindowNotes\WindowNotes.exe" --cmd set "整段新内容"   # 整体覆写(慎用)
"D:\Project\WindowNotes\WindowNotes.exe" --cmd resolve           # 调试:打印识别到的宿主窗口
```

退出码:`0` 成功;`2` WindowNotes 未运行(提示用户启动它);`4` 无法定位宿主窗口(罕见,可改用 `--cmd gettext/settext/appendtext <hwnd>` 显式指定句柄)。

## 约定(重要)

1. **先 `get` 再改**:便签上可能有用户手写的内容,禁止未读先 `set` 整体覆盖;小更新一律用 `append`。
2. 建议格式:便签首行/首段由用户自己写(窗口用途);AI 的进展写在 `## 状态` 小节里,更新该小节时保留其余内容后再 `set`。
3. 便签支持 Markdown:`# 标题`、`**粗体**`、`` `代码` ``、``` 代码块、`- 列表`、`> 引用`、`[链接](url)`。
4. 只有用户明确说"清空/重写便签"时才允许直接整体 `set`。
5. 文本参数含空格/中文时务必加引号;多行内容可在引号内换行传入。
