"""All-time best is a read of stored fitness. It never queues a job."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from app.store import rank_best_models


def _model(model_id, fitness, score=1.0, likes=0, *, kind="model", url=None,
           params=27, license_id="apache-2.0", vram=None, seen="2026-09-01T00:00:00+00:00"):
    return {
        "source_kind": kind,
        "url": url if url is not None else f"https://huggingface.co/{model_id}",
        "score": score,
        "first_seen_at": seen,
        "extra": {
            "model_id": model_id,
            "teacher_fitness": fitness,
            "likes": likes,
            "params_b": params,
            "license": license_id,
            "vram": vram if vram is not None else {"q4_gib": 10, "q5_gib": 12, "q8_gib": 16},
        },
    }


class RankBestModels(unittest.TestCase):
    def test_highest_fitness_is_first_and_the_list_stops_at_ten(self):
        items = [_model(f"org/m{n}", fitness=n % 11, score=n) for n in range(15)]
        ranked = rank_best_models(items)
        self.assertEqual(len(ranked), 10)
        self.assertEqual(ranked[0]["model_id"], "org/m10")
        self.assertEqual(ranked[0]["rank"], 1)
        self.assertEqual(ranked[0]["fitness"], 10)
        self.assertEqual([row["rank"] for row in ranked], list(range(1, 11)))

    def test_ties_break_on_score_then_likes_then_name(self):
        items = [
            _model("org/b", 10, score=2, likes=5),
            _model("org/a", 10, score=3, likes=1),
            _model("org/c", 10, score=2, likes=9),
            _model("org/d", 9, score=100, likes=100),
        ]
        names = [row["model_id"] for row in rank_best_models(items)]
        self.assertEqual(names, ["org/a", "org/c", "org/b", "org/d"])

    def test_duplicate_model_keeps_the_stronger_row(self):
        items = [
            _model("org/same", 8, score=1),
            _model("org/same", 10, score=1),
        ]
        ranked = rank_best_models(items)
        self.assertEqual(len(ranked), 1)
        self.assertEqual(ranked[0]["fitness"], 10)

    def test_skips_rows_that_are_not_scored_models(self):
        items = [
            _model("org/paper", 10, kind="paper"),
            _model("not-a-repo", 10),
            _model("org/missing", True),
            {"source_kind": "model", "extra": {}},
            _model("org/kept", 7),
        ]
        ranked = rank_best_models(items)
        self.assertEqual([row["model_id"] for row in ranked], ["org/kept"])

    def test_blank_url_unless_it_is_that_model_page(self):
        row = rank_best_models([
            _model("org/kept", 10, url="https://example.com/org/kept",
                   vram={"q4_gib": 10, "q5_gib": 20, "q8_gib": 30}),
        ])[0]
        self.assertEqual(row["url"], "")
        self.assertEqual(row["fits"], "runs at Q4 on the 16 GB card")

    def test_main_route_is_read_only(self):
        text = (ROOT / "app" / "main.py").read_text(encoding="utf-8")
        start = text.index('@api.get("/best-models")')
        block = text[start:text.index("@api.get", start + 10)]
        self.assertNotIn("jobs.submit", block)
        self.assertNotIn("def create_job", block)


if __name__ == "__main__":
    unittest.main()
