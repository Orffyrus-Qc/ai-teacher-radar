"""The home page is a reader. It must not grow a harvest button."""
from __future__ import annotations

import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
HOME = ROOT / "app" / "home.html"
MAIN = ROOT / "app" / "main.py"


class HomePage(unittest.TestCase):
    def test_page_reads_and_does_not_start_a_harvest(self):
        text = HOME.read_text(encoding="utf-8")
        self.assertIn(
            "A fitness score is a review. It is not a license and not a download.",
            text,
        )
        self.assertIn("Ten out of ten is still not a pull.", text)
        self.assertIn("This page only reads. It does not start a harvest.", text)
        self.assertIn('fetchJson("/health"', text)
        self.assertIn('fetchJson("/gpu"', text)
        self.assertIn('fetchJson("/queue"', text)
        self.assertIn('fetchJson("/best-models"', text)
        self.assertIn('"/latest?kind="', text)
        self.assertIn('id="tab-best"', text)
        self.assertIn("All-time best", text)
        self.assertIn('id="panel-best"', text)
        self.assertNotIn("method: \"post\"", text.lower())
        self.assertNotIn("method:'post'", text.lower())
        self.assertNotIn("/downloads", text.lower())
        self.assertNotIn('fetch("/jobs"', text)
        main = MAIN.read_text(encoding="utf-8")
        self.assertIn("home.html", main)
        self.assertIn("does not start a harvest", main)
        self.assertIn('/best-models', main)
        self.assertNotIn("_HOME =", main)


if __name__ == "__main__":
    unittest.main()
