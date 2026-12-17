# CMWTAT Digital Edition · win_kozgitix

本仓库是 [TGSAN/CMWTAT_Digital_Edition](https://github.com/TGSAN/CMWTAT_Digital_Edition) 的修改版（GPL-2.0），由 [Mr-losfer](https://github.com/Mr-losfer) 维护。

## 本版特性

- **现代化界面**：黑白蓝极简风格，纯扁平设计（无阴影），页面切换与对话框带过渡动画
- **多语言**：首次启动显示语言选择页（ئۇيغۇرچە / قازاقشا / 中文 / English，默认维吾尔语，维吾尔文与哈萨克文为 RTL 排版），首页右上角可随时切换语言（保留 ja / fr / ru）
- **登录机制**：接入 Losfer 账号扫码登录（t.losfer.cn OAuth：获取二维码 → 轮询状态 → 获取用户信息），登录成功后才能使用软件；登录态使用 Windows DPAPI 加密保存在本地，有效期内自动登录
- **版本检测与内置更新**：对接本仓库的 GitHub Releases（`/releases/latest`），发现新版本后可直接在软件内下载（带进度）并替换重启
- **功能不变**：数字权利激活、版本转换、升级完整版、热补丁权益管理、自动/手动模式、命令行参数（`-a -h -e -l -?`）均保留

界面预览：[docs/ui-preview.html](docs/ui-preview.html)　·　仓库配置集中在 [CMWTAT_DIGITAL/AppConfig.cs](CMWTAT_DIGITAL/AppConfig.cs)

## 发布新版本（内置更新数据源）

1. 以 `Release` 配置编译 `CMWTAT_DIGITAL` 项目（需 NuGet 还原 `packages.config`，并确保 `CMWTAT_DIGITAL/res/clipup.exe` 存在）。
2. 把生成的 `CMWTAT_DIGITAL.exe` 重命名为 `CMWTAT_Digital_Release.exe`，作为资产上传到 GitHub Release（`.github/workflows/release.yml` 会在推送 `v*` 标签时自动完成这一步）。
3. 标签请使用 `v4.0.0.0` 这类四段版本号，程序启动后会调用 GitHub Releases API 与当前版本比较。

---

# Official Site 官方网站

[https://cmwtat.cloudmoe.com]

> [!CAUTION]
> ## Security Announcement
>
> The CMWTAT website has now restored its legitimate download links. However, `cmwtat.cloudmoe.com` was previously compromised, and the download links to the Alibaba Cloud and Amazon Cloud mirrors were replaced with ZIP files containing malicious `.msi` installers. Downloads from GitHub Releases are not confirmed to be affected by this incident.
>
> According to my investigation, the attacker had been scanning the server for some time, and the actual intrusion most likely began on the evening of **August 10, 2026**. The exact time when the malware was uploaded is still under investigation. The file timestamps on the server were also falsified to show dates in 2025.
>
> A normal CMWTAT download should be a standalone `.exe` file, or a ZIP archive containing only one `.exe` file. If a ZIP archive contains an `.msi` file, do not run it.
>
> If you have already run a suspicious file, immediately perform a full scan with up-to-date antivirus software, back up your important data, and reinstall the operating system if possible. Deleting CMWTAT will not affect an activation that has already been completed, and the system will activate automatically after reinstallation.
>
> Thanks to [@efojug](https://github.com/efojug) for reporting this issue in Issue [#115](https://github.com/TGSAN/CMWTAT_Digital_Edition/issues/115).
>
> I sincerely apologize for the inconvenience and risks caused by this incident. I will continue investigating the details of the attack and take greater care to ensure the security of the server, in order to prevent similar incidents from happening again.
>
> ---
> 
> ## 安全公告
>
> 目前 CMWTAT 官网已经恢复正常的下载链接。但此前 `cmwtat.cloudmoe.com` 官网曾遭到入侵，官网指向阿里云、亚马逊云的下载链接被替换为包含恶意 `.msi` 安装包的 ZIP 文件。GitHub Releases 下载不在本次已确认的受影响范围内。
>
> 根据调查，攻击者此前已进行服务器扫描，正式入侵很可能始于 **2026 年 8 月 10 日傍晚**；具体挂马时间仍在调查，服务器文件时间戳也曾被伪造为 2025 年。
>
> CMWTAT 正常下载应为单独的 `.exe`，或 ZIP 内仅包含一个 `.exe`。如果 ZIP 内含 `.msi`，请勿运行。
>
> 若已运行可疑文件，请立即使用杀毒软件全盘查杀、备份重要资料，并在条件允许时重装系统。CMWTAT 被删除不会影响已完成的激活，重装后系统将自动激活。
>
> 感谢 [@efojug](https://github.com/efojug) 在 Issue [#115](https://github.com/TGSAN/CMWTAT_Digital_Edition/issues/115) 中提供报告。
>
> 对由此造成的困扰和风险，我深表歉意。我将持续调查攻击细节，并更加认真地保障服务器安全，避免类似事件再次发生。

<div align="center">

# CloudMoe Windows 10+ Activation Toolkit Digital Edition

<a href="https://trendshift.io/repositories/626?utm_source=repository-badge&amp;utm_medium=badge&amp;utm_campaign=badge-repository-626" target="_blank" rel="noopener noreferrer"><img src="https://trendshift.io/api/badge/repositories/626" alt="TGSAN%2FCMWTAT_Digital_Edition | Trendshift" width="250" height="55"/></a>
&nbsp;
<a href="https://trendshift.io/repositories/626?utm_source=trendshift-badge&amp;utm_medium=badge&amp;utm_campaign=badge-trendshift-626" target="_blank" rel="noopener noreferrer"><img src="https://trendshift.io/api/badge/trendshift/repositories/626/weekly?language=C%23" alt="TGSAN%2FCMWTAT_Digital_Edition | Trendshift" width="250" height="55"/></a>

This toolkit can activate your Windows 10 and Windows 11 use digital license.  

此工具可以使用数字权利激活您的 `Windows 10` 和 `Windows 11`。 

A Windows 10 and Windows 11 digital license activation tool written in CSharp.  

一款使用`CSharp`编写的 `Windows 10` 和 `Windows 11` 数字权利激活工具。

![UI界面截图][UI_image]

</div>

# Usage 使用

### [English Readme](./README.en.md)  

### [中文 Readme](./README.zh.md)  

# License 许可协议

[GPL-2.0](./LICENSE)

# Contributors 贡献者

[https://github.com/TGSAN/CMWTAT_Digital_Edition/graphs/contributors]

[UI_image]:./images/UI.png
[https://cmwtat.cloudmoe.com]:https://cmwtat.cloudmoe.com
[https://github.com/TGSAN/CMWTAT_Digital_Edition/graphs/contributors]:https://github.com/TGSAN/CMWTAT_Digital_Edition/graphs/contributors
