# 网页文件夹直达（Windows）

这是一个单独运行的 Windows 程序。把共享文件夹地址粘贴到顶部输入框，程序将路径转换为 Synology File Station 格式，并在内置浏览器中打开对应文件夹。

例如：

`\\nas-example\共享文件夹\项目\资料` → `/共享文件夹/项目/资料`

也可直接粘贴 `\共享文件夹\项目\资料` 或 `/共享文件夹/项目/资料`。不支持 `C:\...` 等无法确定 NAS 共享目录的盘符路径。

## 使用

1. 解压整个 ZIP，保持 EXE 与三个 DLL 在同一文件夹。
2. 双击 `网页文件夹直达.exe`。
3. 首次使用时，在程序下方的 DSM 网页完成正常登录。若需要动态验证码，也在网页中输入。
4. 粘贴共享文件夹地址后自动跳转；也可按 Enter 或点击“打开文件夹”。

登录会话保存在当前 Windows 用户的 `%LOCALAPPDATA%\网页文件夹直达\BrowserProfile`，以后若会话仍有效，无需重新登录。程序不保存 DSM 账号或密码，也不创建公开分享链接。若 DSM 会话到期，再在内置浏览器登录即可。

源码中的 DSM 地址 `https://nas.example.com/`、QuickConnect 入口和服务器名 `nas-example` 都是示例值。使用前在 `src/NasBrowserJump.cs` 中填入自己的服务器名及 DSM 地址，重新运行 `build.ps1`。程序内也可修改顶部的 DSM 网页地址。目标账号须拥有相应文件夹的访问权限。

程序依赖 Microsoft Edge WebView2 Runtime。Windows 上如未安装，可从微软官方页面安装 Evergreen Runtime：<https://developer.microsoft.com/en-us/microsoft-edge/webview2/>。

## 实现方式与当前验证范围

程序把 UNC 路径的 `\\nas-example` 部分去掉，再把剩余路径编码进 DSM 的 File Station 启动参数。登录过程完全在内置浏览器中进行。首次登录后，程序会重新提交待打开的文件夹地址。

已验证路径转换、网址编码和程序编译。具体 NAS 的登录及文件夹定位需在该设备上验证。

源代码：`src/NasBrowserJump.cs`、`src/NasBrowserJumpStandalone.cs`。构建脚本：`build.ps1`。
