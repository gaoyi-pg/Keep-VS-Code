# Keep VS Code

[English](README.md)

点击 VS Code 窗口右上角的 **×**，直接收起到 Windows 任务栏，保留编辑器运行。点击任务栏里的 VS Code 图标即可恢复窗口。

插件由 VS Code 扩展和同包的 Windows 本地组件组成，组件会随扩展自动启动。

## 安装

1. 从 [Releases](https://github.com/gaoyi-pg/Keep-VS-Code/releases) 下载最新的 **win32-x64.vsix**。
2. 在 VS Code 扩展面板点击 **… → 从 VSIX 安装**。
3. 选择下载的安装包。若出现重新加载窗口的提示，按提示完成。

也可以在安装包所在目录的 PowerShell 中执行以下命令。

```powershell
code --install-extension .\keep-vscode-1.0.0-win32-x64.vsix
```

本版面向 Windows x64 和 Microsoft Visual Studio Code 稳定版，最低版本为 1.100。本地界面实测环境为 Windows 11 25H2 和 VS Code 1.149.0。

## 使用

| 操作 | 效果 |
| --- | --- |
| 点击右上角 × | 直接收起到任务栏。 |
| 点击任务栏里的 VS Code | 恢复窗口。 |
| 命令面板执行 **Keep VS Code：真正退出 VS Code** | 确认后请求正常退出。 |
| 执行 **Keep VS Code：停用关闭到任务栏** | 停止本地组件，恢复普通关闭行为。 |
| 执行 **Keep VS Code：启用关闭到任务栏** | 启动或重新启动本地组件。 |

按 Ctrl+Shift+P 打开命令面板。右下角托盘图标也提供打开和退出入口。多个 VS Code 窗口共享一个组件，所有登记的扩展宿主结束后组件自动停止。

本版处理鼠标点击右上角 ×。Alt+F4 和「文件 → 退出」按 VS Code 对应的行为执行。

## 设置与排查

```json
{
    "closeToTaskbar.enabled": true,
    "keepVSCode.logDirectory": ""
}
```

日志默认保存到 VS Code 的扩展存储目录。可以在 keepVSCode.logDirectory 填写自定义绝对路径，修改后重新加载窗口。组件事件写入该目录下的 native.log。

如果点击关闭未能收起，执行「Keep VS Code：启用关闭到任务栏」可重新尝试启动组件。启动失败信息会显示在 Keep VS Code 输出面板。

Windows 组件根据 Code.exe 完整路径和原生关闭按钮的命中结果判断目标窗口，并按用户和安装路径维护单例。组件退出时释放鼠标钩子。

## 从源码构建

在 Windows 上安装 Python 3.9 或更高版本、Node.js 18 或更高版本。构建使用本机 Windows .NET Framework 中的 C# 编译器。

```powershell
python scripts/build.py
```

构建过程会运行扩展测试、检查 JavaScript 语法、编译本地组件，并将 VSIX 安装包生成到 dist 目录。源码位于 src/extension.js 和 native/KeepVSCode.cs。

扩展保留原型版的标识 gaoyi-local.close-to-taskbar，以便直接升级已经安装的试用版。
