"""Synthetic timing examples for Python 3.9+."""
from pathlib import Path
import runpy
from types import SimpleNamespace

logic = runpy.run_path(str(Path(__file__).with_name("evidence.py")))
MS = 1_000_000


def main():
    print("合成デモ  /  終了通知と入力の失効")
    for retired in (40, 25):
        trace = {"許可受信": 10, "期限通知": 20, "終了件数一致": 30, "入力失効": retired}
        verdict = logic["xr_terminal_evidence"](trace, failed=False)
        print(f"  件数一致 30 ms、失効 {retired} ms → {verdict}")

    print("\n合成デモ  /  平均値が同じ2つの表示")
    for label, intervals in [("均等", [20] * 20), ("一時停止あり", [10] * 19 + [210])]:
        timing = logic["XRIntervals"]()
        for interval in intervals:
            timing.add(interval * MS)
        count, p50, p95, p99, longest = timing.summary()
        print(f"  {label}  平均 {1000 * count / sum(intervals):.0f} Hz"
              f"  p95 {p95} ms  最大 {longest} ms")

    print("\n合成デモ  /  表示喪失の通知が来た時点での経過時間")
    watch = SimpleNamespace(recent_draws=[(0, 5 * MS, 10 * MS), (1, 10 * MS, 35 * MS)])
    ages = logic["recent_draw_ages"](watch, (1, 60 * MS))
    for capture, draw in ages:
        print(f"  対象面の取得から {capture} ms、描画から {draw} ms（通知遅延を含む）")


if __name__ == "__main__":
    main()
