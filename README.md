# 学习计划

学习计划是一款面向个人学习场景的 Windows 桌面课程管理工具，支持 B 站扫码登录、收藏视频读取、本地课程导入、合集与单视频管理、最近观看记录同步、学习进度跟踪、科目分类、课程移除与恢复，以及桌面学习进度悬浮窗。

## 技术栈

- C#、WPF、.NET Framework 4.8
- Node.js 后端，用于调用 B 站接口和处理本地数据
- OpenGL / GLSL 液态玻璃渲染
- WPF 与 OpenGL 混合桌面界面

界面设计参考 `DESIGN-apple.md` 和 Apple Design。液态玻璃效果参考并包含 `bilalgursen/liquid-glass` 的 MIT 许可源码，详见 `third-party/liquid-glass/LICENSE.txt`。

## 直接使用

Windows 10/11 用户可以下载 `dist/学习计划.exe`。这是便携式程序，第一次启动后会在程序所在盘的根目录创建 `学习计划` 数据目录。程序不会把登录信息写入 GitHub 仓库。

## 从源码构建

需要 64 位 Windows、Windows PowerShell 5.1 和 .NET Framework 4.8。关闭正在运行的程序后，在仓库根目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

构建产物为 `build/学习计划.exe`。构建脚本使用 `third-party/node/node.exe`，Node 运行库许可证保存在同目录中。

## 数据与隐私

登录缓存、课程进度和观看记录只保存在本机的 `学习计划/data` 目录。公开仓库不包含任何账号数据、登录缓存、Cookie、Token 或本地课程数据。二次开发时请勿把运行目录中的 `data` 提交到 Git。

## 许可证

本项目使用 MIT License。第三方组件仍受其各自许可证约束，请阅读 `NOTICE.md` 和 `third-party` 下的许可证文件。
