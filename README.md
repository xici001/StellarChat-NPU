# 星间来信 · StellarChat NPU

Windows 桌面角色聊天，默认使用本地模型，也可接入 OpenAI 兼容 API。把窗口调成玻璃或全透明，缩成带输入框的悬浮球，边玩边聊。可以编辑角色、单独管理每个角色的记忆，也可以在授权后让角色看看当前画面。

[**下载 Windows x64 版**](https://github.com/xici001/StellarChat-NPU/releases/latest) · [语音配置](voices/README.md) · [反馈问题](https://github.com/xici001/StellarChat-NPU/issues)

<p><img src="docs/welcome.png" width="340" alt="小星的聊天窗口和玻璃背景"> <img src="docs/settings.png" width="340" alt="选择推理设备、模型和音色"></p>

## 第一次使用

1. 在 Releases 下载 `StellarChat-1.7.0-win-x64.zip`。解压到自己有写入权限的独立文件夹。请保留目录结构。发行包带 .NET 运行时，不需要安装开发工具。
2. **只用 API** 可以直接打开 `StellarChat.exe`，跳到下方的 [API 设置](#接入-api-模型)，无需下载本地大模型。**使用本地模型** 请双击 **Install.cmd**，按提示先选设备，再选模型。首次安装要连接 GitHub 和 Hugging Face。程序会校验下载文件，安装中断后可以重新运行。无需管理员权限。
3. 看到 Ready 后，双击 **StellarChat.exe**。显示「待机」时就能发消息。第一条消息会加载模型。点齿轮，在「相处设置」里可以选择预加载。
4. 默认角色「小星」可以直接聊。点「编辑人设与开场白」改名字、性格和关系，或者导入角色卡。想听声音就选本机音色，点「试听」，勾选自动朗读并保存。

建议使用 Windows 11 x64。首次运行可能需要等系统完成扫描。安装脚本不安装或修改硬件驱动。如果 Windows 提示缺少 VC++ 运行库，请安装 [Microsoft x64 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist)。

## 接入 API 模型

打开 **相处设置 → 对话模型 → API · OpenAI 兼容**。此模式使用 [Chat Completions](https://developers.openai.com/api/reference/resources/chat) 接口，服务商需支持 `POST /chat/completions` 和 `messages`。仅提供 Responses 或原生 Messages 协议的服务需要另行适配。

1. 填入服务商的 **Base URL** 或完整请求地址。例如 `https://api.openai.com/v1`，也可填本机已启动的兼容服务地址，如 `http://127.0.0.1:1234/v1`。纯域名会自动补全 `/v1/chat/completions`。远程地址使用 HTTPS，本机回环地址可用 HTTP。
2. 填写**模型 ID** 和 **API Key**，免密服务可留空。支持 Bearer 认证。点**测试连接**只发送一条简短测试消息，不附带聊天、角色卡、图片或记忆。测试和正常调用都可能计费。
3. 点**保存设置**。如果服务只支持整段回复，可以关闭“流式接收回复”。切回本地时，选择已安装的设备和模型并保存即可。

<img src="docs/api.png" width="340" alt="API 接口地址、模型、密钥及分享选项">

**数据范围**　API 会收到本轮消息或麦克风转写、角色设定和示例、称呼、个人偏好及当前时间。默认不发历史。要连续多轮聊天，勾选“附带近期对话和相关记忆”，它可能包含此前本地对话或关于截图的文字。记忆检索还受记忆开关控制。

**图片与后台**　API 模式暂停自动看屏、定时陪伴和后台主动消息。对支持图片的模型，可勾选“允许手动发图”，框选后需逐次确认，所选图片与 OCR 文字会一并发送。语音输入与朗读仍在本机运行。思考行为由服务商模型决定。

**密钥**　密钥通过 Windows 当前账户的 [DPAPI](https://learn.microsoft.com/zh-cn/dotnet/api/system.security.cryptography.protecteddata) 保护并绑定接口地址。更换地址需重新提供密钥或勾选清除。不要将密钥放入地址、角色卡或截图。切回本地会保留 API 配置，清除密钥请在 API 设置中勾选后保存。

## 同步朗读与麦克风

**只显示、不朗读的提示**　角色的系统提示词约定使用半角 `[<…>]`。例如 `[<停顿半秒，语气放平>]嗯，别担心。` 只读出“嗯，别担心。”。普通括号、未标记的动作和不完整的标记仍会交给语音引擎。提示保留在屏幕和记录中，自动朗读与手动重读遵循同一规则。标记不会直接控制停顿时长、情绪或音高。

**中文报数** 支持中英文千分位、元角分、万、亿和百分比。例如 `12,345.60 元` 读作“一万二千三百四十五元六角”。主窗口和悬浮球在读到这笔金额时一次显示完整数值。聊天记录、复制的文本和显示格式保持原样。超过两位小数时按原精度逐位读出小数部分。

打开「相处设置 → 语音回复」，选好音色，勾选「自动朗读回复，文字随声音显示」并保存。主窗口与悬浮球上的喇叭可以切换朗读。系统音色不需要下载音色包。首次合成可能需要数秒。朗读开启时，客户端按句合成、播放和显示，播放前一句时会准备后一句。文字根据声卡播放位置和音频停顿逐步显示，个别字与实际发音可能有偏差。关闭朗读会立即补全已生成的文字。

**想开口聊天时**，在解压目录中额外运行一次 **Install-Microphone.cmd**，下载约 190 MiB 的本地中文识别组件。安装不会打开麦克风。启动应用后，在齿轮设置的「麦克风对话」中选好方式，点主窗口或悬浮球输入框旁的麦克风开始。

| 方式 | 如何使用 |
| --- | --- |
| 仅转写 | 话音停下后把文字填进输入框，允许检查、改字和手动发送 |
| 单句对话（默认） | 点一次说一句，停顿约 1.2 秒后自动发送。打开朗读就能听到回复 |
| 连续对话 | 先启用朗读。点一次进入，角色说完后短暂停顿再收听下一句。建议戴耳机 |

再点方块或按 Esc 结束当前语音输入，已发出的消息会保留。收起悬浮球、最小化或进入托盘时也会停止收听。每次最长约 28 秒，约 9 秒没听到有效声音会结束。连续模式不会在下次打开软件时自行开启。录音只在本机内存中处理，发出的转写文字与普通消息一样保存在本地。说话环境里的人声和噪声也可能被识别，涉及敏感内容时推荐「仅转写」。

识别使用 [whisper.cpp b5907](https://github.com/ggml-org/whisper.cpp/releases/tag/b5907) 与 [Whisper Small Q5_1](https://huggingface.co/ggerganov/whisper.cpp/tree/5359861c739e955e79d9a303bcbc70fb988958b1)，使用 CPU 四线程，识别完成后进程退出。麦克风识别、角色朗读、对话模型的设备配置相互独立。更多说明见 [语音配置](voices/README.md)。

## 选哪台设备

| 用途 | 设备 | 运行方式 |
| --- | --- | --- |
| 对话和可选图片 | API | 自选 OpenAI 兼容服务，模型托管在所选服务端 |
| 对话和图片 | NPU | AMD XDNA 2 与兼容驱动，使用 [FastFlowLM 1.0.17](https://github.com/ROCm/FastFlowLM/releases/tag/v1.0.17)。加载后核对模型和 NPU 状态 |
| 对话和图片 | GPU | [llama.cpp b13710](https://github.com/ggml-org/llama.cpp/releases/tag/b13710) 的 Vulkan 版本。使用第一块 Vulkan 设备，检查是否有模型层装到显卡上 |
| 对话和图片 | CPU | llama.cpp 的 CPU 版本。关闭模型和视觉投影的 GPU 卸载，使用 4 个推理线程 |
| 语音 | CPU | Windows SAPI 系统音色，或可选的本地 ONNX 音色包 |
| 语音 | GPU | 可选音色包与 DirectML。声学模型的部分计算交给 GPU，其他步骤仍在 CPU 上 |
| 语音 | NPU 优先 | 实验功能。需要额外的兼容 FLM 和 Qwen3-TTS。内置安装脚本使用的 FLM 1.0.17 不支持该接口，选此项时会回退到同一音色包的 CPU 合成 |

每天聊天可从 **Qwen3.5-4B** 开始。内存吃紧时可切换到 2B。图像投影和模型的合计下载量约为下表所示，实际运行内存还包括上下文、视觉处理、系统组件和可选语音。

| 模型 | NPU2 | CPU / GPU 共用 GGUF |
| --- | ---: | ---: |
| 0.8B | 0.72 GiB | 0.69 GiB |
| 2B | 1.88 GiB | 1.82 GiB |
| 4B | 3.19 GiB | 3.18 GiB |
| 9B | 7.61 GiB | 6.15 GiB |

可以多次运行安装程序，或者在程序所在目录用 PowerShell 选择组合。安装完成后，重新打开设置，选择标为「已安装」的设备和模型并保存。聊天模型每次只加载一个。选定的聊天设备启动失败时会提示，切换失败时会尝试恢复上一次的选择。检索、图像预处理和系统界面仍会使用 CPU。

```powershell
.\Install.ps1 -Device NPU -Model 4B
.\Install.ps1 -Device GPU -Model 2B
.\Install.ps1 -Device CPU -Model 2B
.\Install.ps1 -Device GPU -Model 2B -CheckOnly
```

`-CheckOnly` 检查本地引擎入口和模型文件，校验模型大小与 SHA-256。权重分别来自 [FastFlowLM](https://huggingface.co/FastFlowLM)、[Unsloth](https://huggingface.co/unsloth) 与 [BGE 中文检索模型](https://huggingface.co/Xenova/bge-small-zh-v1.5)。具体版本和下载地址见 [assets.lock.json](assets.lock.json)。

## 聊天和记忆

- **窗口**　按 Ctrl + T 切换全透明和玻璃。点右上角「悬浮球」缩成小窗。点头像可收起或展开输入区。Enter 发送，Shift + Enter 换行。用 `StellarChat.exe --orb` 或 `--tray` 可以直接打开小窗或进入托盘。关闭窗口后进程可能仍在后台，退出时请在托盘选「退出并释放模型」。
- **角色**　支持本地 JSON 和含角色数据的 PNG。参考 [默认角色卡](characters/Default.json)。编辑后可恢复原卡。每个角色分别保存人设调整、语音偏好、聊天和记忆。
- **记忆**　点「记忆」添加、修改或忘记一件事。可以右键删除单条消息，或在「清除记忆」中按关键词筛选和批量勾选。清空对话会删除该角色的聊天与关联自动记忆，保留人设、独立手记和其他角色。删除前可以备份。
- **本地思考**　点击「思考」让模型多花一点时间处理复杂问题，可以跳过或停止。模型有时会答错，尤其是小模型、密集文字和较长的历史对话。
- **语音**　默认关闭。可试听、切换音色、调节语速和音量。新消息会打断上一句。关闭语音立即释放本地合成进程，空闲约 90 秒也会释放。系统音色仅支持 CPU。详见 [安装可选语音](voices/README.md)。

## 看屏与隐私

**本地模式** 下可用「看屏幕」或 Ctrl + Alt + S 手动框选。按需看屏工具能根据当前消息请求一帧画面。首次会询问「仅这一次」或「本次运行允许」。允许后，聊天窗口所在显示器的**整个可见画面**都可能被读取，包括通知。点眼睛图标撤销，或发送「关闭自动看屏」。另有单独开启的 30 分钟定时看屏陪伴。分享前请移开敏感内容。

本地推理服务绑定本机回环地址。模型和依赖就绪后可以离线聊天。对话库不保存截图，但回复可能复述画面内容。聊天与记忆存放在 `memory/journal.sqlite3`，配置在 `config/settings.json`，聊天、角色资料和一般设置未加密，API 密钥单独加密。请勿公开自己的安装目录、日志、备份或真实聊天截图。模型回答和记忆检索可能有误。

## 编译和测试

在 Windows x64 上安装 .NET 10 SDK，在仓库根目录执行以下命令。项目使用 WPF 和 Windows SQLite。

```powershell
dotnet publish .\src\StellarChat.csproj -r win-x64 -c Release --self-contained true -o .\published
Copy-Item .\published\StellarChat.exe .\
.\Install.ps1 -Device CPU -Model 2B
.\StellarChat.exe
```

应用附带 `--options-test` 诊断入口，在当前工作目录的 `options-check` 下创建并重置测试数据。请从空白测试工作目录运行，保持与个人数据隔离。测试按已安装设备检查角色及音色配置、模型切换和对话。NPU 专项测试另有 `--screen-test`，会使用合成的测试画面。

可用 `--sync-test --with-chat` 在独立的 `sync-check` 目录测试同步朗读，测试会把送往声卡的采样置零。可选的语音输入自测使用合成的测试音频，不会读取实体麦克风。

v1.7.0 在 Windows 上验证了 25 组语音标记与原文保留用例、20 组中文数字读法、分块接收、同步字幕和 NPU 对话。API 使用隔离的模拟响应和本机 HTTP 服务测试，未调用第三方付费模型。中文系统音色及本地中文合成音色均已参与测试。麦克风识别流程通过合成语音测试，未验证实体麦克风的拾音效果。此前在一台 Windows 设备上测试过 4B 与 2B 的 NPU 切换、2B 的 Vulkan 和 CPU 图文问答、可选语音的 CPU 及 DirectML 合成。0.8B、9B 和 NPU 语音未作端到端验证。不同驱动与硬件上的速度、内存占用和兼容性会有差异。

## 许可

本项目的原创客户端代码与示例角色采用 [MIT 许可](LICENSE)。第三方依赖见 [licenses](licenses)。模型、推理引擎和外部角色素材按各自许可使用。发行包不含第三方游戏角色卡、图片、声音参考、模型权重或用户数据。请只使用有权使用的素材。
