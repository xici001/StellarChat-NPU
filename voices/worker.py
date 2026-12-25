"""Line-delimited local IPC for the optional ONNX GSV v2 speech pack."""
import base64
import contextlib
import gc
import io
import json
import os
from pathlib import Path
import re
import sys
import wave

ROOT = Path(__file__).resolve().parent
PACK = ROOT / "ONNX_aimisiV2"
os.environ.update(HF_HUB_OFFLINE="1", TOKENIZERS_PARALLELISM="false",
                  OMP_NUM_THREADS="3", OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1")


def load_engine(device):
    if device == "GPU":
        sys.path.insert(0, str(ROOT / "directml"))
    import onnxruntime as ort
    import jieba
    import jieba.posseg
    # The Windows build uses the pure Python implementation of the same API.
    sys.modules["jieba_fast"] = jieba
    sys.modules["jieba_fast.posseg"] = jieba.posseg
    base = ort.InferenceSession
    if device == "GPU" and "DmlExecutionProvider" not in ort.get_available_providers():
        raise RuntimeError("DirectML unavailable")

    class SpeechSession(base):
        def __init__(self, model, sess_options=None, **kw):
            opt = sess_options or ort.SessionOptions()
            opt.intra_op_num_threads = 3
            opt.inter_op_num_threads = 1
            opt.enable_cpu_mem_arena = False
            opt.enable_mem_pattern = False
            opt.add_session_config_entry("session.disable_prepacking", "1")
            opt.add_session_config_entry("session.intra_op.allow_spinning", "0")
            opt.add_session_config_entry("session.inter_op.allow_spinning", "0")
            gpu = device == "GPU" and isinstance(model, (str, Path)) and Path(model).name in (
                "vits_v2pro.onnx", "t2s_encoder_fp32.onnx", "RoBERTa.onnx")
            if gpu:
                opt.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
                kw["providers"] = ["DmlExecutionProvider", "CPUExecutionProvider"]
            super().__init__(model, sess_options=opt, **kw)
            if gpu and "DmlExecutionProvider" not in self.get_providers():
                raise RuntimeError("GPU initialization failed")

    ort.InferenceSession = SpeechSession
    sys.path.insert(0, str(PACK))
    from infer import AimisiOnnx
    engine = AimisiOnnx(PACK, ["CPUExecutionProvider"])
    if device == "GPU" and "DmlExecutionProvider" not in engine.vits.get_providers():
        raise RuntimeError("Voice model requires DirectML")
    # Only the fixed reference uses these two sessions. The engine has already
    # computed its acoustic and speaker features for all subsequent utterances.
    engine.hubert = engine.speaker = None
    gc.collect()
    return engine


def synthesize(engine, text, volume, speed):
    import numpy as np
    text = re.sub(r"https?://\S+", "", text)
    text = re.sub(r"[\x00-\x1f*#~_\x60]+", " ", text).strip()
    if not re.search(r"[0-9a-zA-Z\u3400-\u9fff]", text):
        raise ValueError("No spoken input")
    if len(text) > 420:
        raise ValueError("Long input")
    # Keep natural pitch. The pack changes speaking rate in the acoustic model.
    wav = engine.synthesize(text, language="zh", seed=42, top_p=0.9, temperature=0.95,
                            text_split_method="cut2" if len(text)>45 else "cut0",
                            speed_factor=max(.85, min(1.2, speed)), fragment_interval=.18)
    if not np.isfinite(wav).all() or len(wav) < 2000:
        raise ValueError("No audio")
    audio = (np.clip(wav, -1, 1) * (32760 * max(0, min(1, volume)))).astype("<i2")
    result = io.BytesIO()
    with wave.open(result, "wb") as f:
        f.setparams((1, 2, 32000, 0, "NONE", ""))
        f.writeframes(audio.tobytes())
    return base64.b64encode(result.getvalue()).decode("ascii")


def main():
    engine = None
    if "--warm" in sys.argv:
        # Begin loading while the chat model is producing the first clause.
        with contextlib.redirect_stdout(io.StringIO()):
            engine = load_engine("GPU" if "--gpu" in sys.argv else "CPU")
    for line in sys.stdin.buffer:
        try:
            request = json.loads(line)
            with contextlib.redirect_stdout(io.StringIO()):
                if engine is None:
                    engine = load_engine("GPU" if "--gpu" in sys.argv else "CPU")
                data = synthesize(engine, request["text"], float(request.get("volume", .85)),
                                  float(request.get("speed", 1.0)))
            reply = {"wav": data}
        except Exception as exc:
            # Diagnostics never include the user's message.
            reply = {"error": type(exc).__name__}
        print(json.dumps(reply, separators=(",", ":")), flush=True)


if __name__ == "__main__":
    main()
