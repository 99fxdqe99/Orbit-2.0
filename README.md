# 星轨 ORBIT 2.0 · 预发布版

由 **LIDE** 开发的 Windows 本地代理管理工具。免费使用，自备线路。支持按应用分配 HTTP 或 SOCKS5 上游、查看端口回传、管理订阅日期和核对浏览器环境。

## 第一次使用

1. 在 Windows 上将程序解压到可写目录，或从源码编译。首次启动可按需选择权限。
2. 填写代理地址与服务端口。默认协议为 HTTP。SOCKS5 地址请明确加上 socks5:// 前缀。暂不支持 HTTPS 上游。代理连接本身不提供传输加密，仅使用可信网络和服务器。
3. 完全退出需要管理的应用，再从星轨启动。通过「环境体检」查看线路探测和端口回传。普通模式可先重试，严格强退可能丢失未保存的工作。

[详细说明](docs/使用说明.txt) · [测试范围](docs/检查记录.md)

## 隐私与限制

- 星轨不会接管全机流量。应用可能忽略代理。切换主线后，已建立的连接可能继续使用旧线路。
- 时区和语言是偏好。Windows 上测试的 Chrome 和 Edge 均沿用了系统时区。IP 评分不能预测账号状态。
- 转发时会访问 ipify 和 ip-api 检测出口和位置，ip-api 使用 HTTP。可选的风险查询会将出口 IP 发给 IPQuery 和 IPLover。代理凭据用于上游认证。
- 线路配置使用 Windows DPAPI。订阅记录保存在本地，启用订阅时可能读取本地接口和文件。局域网共享无密码，请仅在可信网络使用。
- 隐私模式用于减少显示信息。分享前检查截图和导出内容，勿上传运行目录、线路凭据、订阅记录或备份。反馈 Bug 时请使用虚构数据。

## 构建及验证

Windows、.NET Framework 4.x 和 PowerShell。请从仓库根目录运行。

    .\build.ps1
    .\tests\run.ps1

程序生成到 release 目录。测试还需 Python 3.10+、Node.js、Chrome 和 Edge。测试会启动临时进程、使用本机端口和临时浏览器资料，并验证测试进程的关闭行为。请查看输出中列出的 FAIL 项。

安装器使用 WiX Toolset 3，在根目录完成程序构建后运行以下命令。

    candle.exe -out release\Orbit.wixobj installer\Orbit.wxs
    light.exe -ext WixUIExtension -cultures:zh-CN -out release\Orbit.msi release\Orbit.wixobj

## 许可

[MIT](LICENSE) · Copyright 2026 LIDE。二维码依赖 QRCoder 1.6.0 的许可见 [第三方声明](src/QRCoder-LICENSE.txt)。
