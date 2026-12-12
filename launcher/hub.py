"""Local MyPhone task feed. Use the same experiment name for successive updates."""
import json
import os
import time
from pathlib import Path


class Hub:
    def __init__(self, task_id=None, directory=None):
        self.directory = Path(directory or os.environ.get("MYPHONE_TASKS")
                              or Path(os.environ["LOCALAPPDATA"]) / "MyPhone" / "tasks")
        self.directory.mkdir(parents=True, exist_ok=True)
        self.path = self.directory / (str(task_id or os.getpid()) + ".json")
        self.state = {}

    def update(self, experiment=None, progress=None, **values):
        if experiment is not None:
            self.state["experiment"] = str(experiment)
        if progress is not None:
            if not 0 <= progress <= 1:
                raise ValueError("progress must be in [0, 1]")
            self.state["progress"] = progress
            self.state["status"] = "完成" if progress == 1 else "运行中"
        self.state.update(values, updated=int(time.time()))
        if "loss" in values:
            self.state["loss_history"] = (self.state.get("loss_history", []) + [float(values["loss"])])[-120:]
        tmp = self.path.with_suffix(".tmp")
        tmp.write_text(json.dumps(self.state, ensure_ascii=False, allow_nan=False), encoding="utf-8")
        os.replace(tmp, self.path)


_default = None


def update(experiment=None, progress=None, **values):
    global _default
    if _default is None:
        _default = Hub()
    _default.update(experiment, progress, **values)


if __name__ == "__main__":
    demo = Hub("example")
    for step in range(31):
        demo.update("示例 · 迭代任务", step / 30, iteration=step,
                    loss=round(1 / (step + 1), 5), eta=f"{30-step} s")
        time.sleep(1)
