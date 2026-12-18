import unittest
from acceptance import native_inventory

LIB = ["lib/arm64-v8a/" + name for name in ("libxul.so", "libbrave_probe.so", "libtor.so")]
class Negative(unittest.TestCase):
    def test_inventory(self):
        self.assertEqual(native_inventory(LIB, "arm64-v8a"), LIB)
        for rows, abi in [(LIB, "x86_64"), (LIB[1:], "arm64-v8a"), (LIB + [LIB[0]], "arm64-v8a"),
                          (LIB + ["lib/x86_64/libtor.so"], "arm64-v8a")]:
            with self.assertRaises(ValueError):
                native_inventory(rows, abi)

if __name__ == "__main__":
    unittest.main()
