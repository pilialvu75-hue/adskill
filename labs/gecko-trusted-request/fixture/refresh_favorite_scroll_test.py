"""Closed synthetic picker XML only; does not interact with apps or real content."""
import unittest
from refresh_favorite_scroll import PACKAGE, coords

def fixture(names, package=PACKAGE, title="Bookmarks", extra=""):
    rows="".join(f'<node package="{package}" text="{name}"/>' for name in names)
    return (f'<hierarchy><node package="{package}" text="{title}"/>'
            f'<node package="{package}" content-desc="Search by name or address"/>'
            f'<node package="{package}" class="android.widget.ListView" scrollable="true" bounds="[18,181][702,1226]">'
            f'{rows}</node>{extra}</hierarchy>')

class ScrollProof(unittest.TestCase):
    def test_down_to_offscreen_older_row(self):
        xml=fixture(["Generic legacy fixture","Dotted fixture","Manual fixture"])
        self.assertEqual(coords(xml,"Selected fixture"),(360,1017,360,390))
    def test_up_to_offscreen_newer_row(self):
        xml=fixture(["Manual fixture","Unchecked fixture","Selected fixture"])
        self.assertEqual(coords(xml,"Generic fixture"),(360,390,360,1017))
    def test_refuse_arbitrary_rows_foreign_pickers_or_ambiguity(self):
        names=["Manual fixture","Unchecked fixture","Selected fixture"]
        xml=fixture(names)
        self.assertIsNone(coords(xml,"Not synthetic"))
        self.assertIsNone(coords(xml,"Manual fixture"))
        self.assertIsNone(coords(fixture(names,"foreign.app"),"Generic fixture"))
        self.assertIsNone(coords(fixture(names,title="Other window"),"Generic fixture"))
        self.assertIsNone(coords(fixture(["Selected fixture","Manual fixture"]),"Generic fixture"))
        self.assertIsNone(coords(fixture(names,extra=f'<node package="{PACKAGE}" class="android.widget.ListView" scrollable="true"/>'),"Generic fixture"))
        self.assertIsNone(coords(fixture(["Generic legacy fixture","Dotted fixture","Manual fixture"]),"Generic fixture"))

if __name__=="__main__":
    unittest.main()
