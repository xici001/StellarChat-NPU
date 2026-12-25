# 语音设置

## 系统音色

无需安装模型。在「相处设置 → 语音回复」选择本机 Windows SAPI 音色并试听。保存后可从主窗口和悬浮球上的喇叭按钮切换。每个角色分别记住语音开关、音色、音量、语速和设备。

## 可选的本地合成

本版本的 ONNX 适配器支持 [Aemeath ONNX GSV 的完整 FP32 包](https://huggingface.co/Mark42IRP/Aemeath_onnx_GSV_model/tree/96480f58cc69fea41b840f1f15118d170778f0ae)。这是独立第三方项目，包含推理代码和参考音频。请先阅读其许可与说明，确认拥有所需使用权，并自行检查来源。软件不会代为获取该包。普通音频文件无法直接作为此适配器的输入。

1. 将完整包解压到临时目录。找到直接含有 `SHA256SUMS.txt`、`infer.py`、`character` 与 `common` 的 `ONNX_aimisiV2` 文件夹。
2. 退出客户端。在主程序目录中运行下列命令，把示例路径换成解压后的路径。第一条只校验 50 个文件。第二条安装 CPU 合成和可选 GPU 组件。只需要 CPU 时去掉 `-DirectML`。
3. 再次打开程序，点齿轮，先选「爱弥斯 · 中文（本地合成）」，再选语音设备，试听后保存。选择系统音色时设备菜单会锁定为 CPU。

```powershell
.\Install-Voice.ps1 -Pack 'D:\Downloads\ONNX_aimisiV2' -CheckOnly
.\Install-Voice.ps1 -Pack 'D:\Downloads\ONNX_aimisiV2' -DirectML
```

安装脚本把 Python 3.11.9 和固定版本的依赖安装在本目录。依赖下载自 python.org 和 PyPI，校验值见 [voices.lock.json](../voices.lock.json) 和安装脚本。脚本不修改系统 PATH。安装完成后不再需要临时解压目录。已安装的 CPU 版可再执行 `..\Install-Voice.ps1 -DirectML`（从 voices 文件夹执行）添加 GPU 支持。

## 设备差异

- **CPU** 使用本地 ONNX 模型。冷启动会加载权重，后续句子通常快得多。关闭语音或退出程序会结束语音进程。
- **GPU** 通过 DirectML 运行 VITS、文本编码器等部分计算。自回归解码和部分算子仍在 CPU 执行。没有兼容的 DirectML 设备时，请改用 CPU。
- **NPU 优先** 是实验选项。[FastFlowLM 的 Qwen3-TTS 文档](https://fastflowlm.com/docs/models/qwen3-tts/) 要求至少 1.0.18。安装脚本固定的 1.0.17 会使用上述 CPU 音色。若你已有支持该接口的 Windows 版 FLM，可在独立安装目录使用配套的 `runtime/flm.exe`、`runtime/model_list.json` 和完整 [Qwen3-TTS Base NPU2 模型](https://huggingface.co/FastFlowLM/Qwen3-TTS-12Hz-1.7B-Base-NPU2)，目录名为 `models/Qwen3-TTS-12Hz-1.7B-Base-NPU2`。客户端会尝试启动本机语音服务，使用本地参考音频。缺少依赖、服务启动失败或请求超时会转到 CPU。NPU 路径尚未实机验证，音色与语速可能不同。

合成时只把本轮回复送入本机语音进程。试听会播放固定的问候语。聊天语音在内存中播放，客户端不会将每次朗读自动导出为 WAV。
