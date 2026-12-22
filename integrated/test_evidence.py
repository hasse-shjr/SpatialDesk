"""Offline checks for the same functions that the supervisor calls."""
from pathlib import Path
import runpy
from types import SimpleNamespace
import unittest

logic = runpy.run_path(str(Path(__file__).with_name("evidence.py")))
terminal = logic["xr_terminal_evidence"]
ages = logic["recent_draw_ages"]
MS = 1_000_000


class ShutdownTests(unittest.TestCase):
    def setUp(self):
        self.trace = {"許可受信": 10, "停止通知": 20, "終了件数一致": 30, "入力失効": 40}

    def test_ordered(self):
        self.assertEqual(terminal(self.trace, failed=False), "停止通知・件数照合後に失効")

    def test_late_counts(self):
        self.trace["入力失効"] = 25
        self.assertEqual(terminal(self.trace, failed=False), "入力失効が件数確認より先")

    def test_no_notice(self):
        del self.trace["停止通知"]
        self.assertEqual(terminal(self.trace, failed=False), "終了証拠不足")

    def test_failure_overrides_matching_counts(self):
        self.assertEqual(terminal(self.trace, failed=True), "受信器異常・再送禁止")

    def test_inverted_and_invalid_times(self):
        self.trace["停止通知"] = 35
        self.assertEqual(terminal(self.trace, failed=False), "終了順序不一致")
        self.trace["停止通知"] = True
        self.assertEqual(terminal(self.trace, failed=False), "終了時刻不明")


class DisplayTests(unittest.TestCase):
    def test_empty_and_negative(self):
        bins = logic["XRIntervals"]()
        bins.add(-1)
        self.assertIsNone(bins.summary())

    def test_gap_despite_regular_median(self):
        bins = logic["XRIntervals"]()
        for interval in [10] * 19 + [210]:
            bins.add(interval * MS)
        self.assertEqual(bins.summary(), (20, 10, 10, 210, 210))

    def test_overflow_bin_retains_maximum(self):
        bins = logic["XRIntervals"]()
        bins.add(1100 * MS)
        self.assertEqual(bins.summary(), (1, ">1000", ">1000", ">1000", 1100))

    def test_wrong_slot_and_reversed_clocks(self):
        watch = SimpleNamespace(recent_draws=[
            (0, 1, 2), (1, 20, 10), (1, 0, 2), (1, 10, 80 * MS), (1, 10 * MS, 35 * MS)
        ])
        self.assertEqual(ages(watch, (1, 60 * MS)), ((50, 25),))
        self.assertEqual(ages(watch, None), ())


if __name__ == "__main__":
    unittest.main()
