import io
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import checkpoints
import install

class SetupTests(unittest.TestCase):
    def test_memory_profiles(self):
        from engine import preset
        self.assertEqual(preset(6.9,8), ("Balanced",16,8192))
        self.assertEqual(preset(5,8)[0], "Compact")
        self.assertEqual(preset(5.8,6)[0], "Compact")
        self.assertEqual(preset(3,4)[0], "Minimal")

    def test_prebuilt_skips_compilation(self):
        with TemporaryDirectory() as temp:
            root=Path(temp)
            (root/"app").mkdir()
            (root/"app/JonzStemStudio.exe").touch()
            with patch.object(install,"ROOT",root), patch.object(install,"run") as run, patch.object(install,"download") as download, patch("builtins.input",side_effect=["YES","1","n"]):
                install.setup()
                self.assertFalse(any("publish" in call.args for call in run.call_args_list))
                download.assert_called_once_with("deformer_s.pt",root/"models")

    def test_refusal_does_not_install(self):
        with patch("builtins.input", return_value="NO"), patch.object(install, "run") as run:
            install.setup()
            run.assert_not_called()

    def test_incomplete_download_is_rejected(self):
        with TemporaryDirectory() as tmp:
            with patch("urllib.request.urlopen", return_value=io.BytesIO(b"bad checkpoint")):
                with self.assertRaises(ValueError):
                    checkpoints.download("deformer_s.pt", Path(tmp))
            self.assertEqual(list(Path(tmp).iterdir()), [])

    def test_unrecognized_file_is_rejected(self):
        with self.assertRaises(ValueError):
            checkpoints.verify(Path("unlisted.pt"))

    def test_verified_file_is_reused(self):
        with TemporaryDirectory() as tmp, patch.dict(checkpoints.HASHES, {"test.pt": checkpoints.hashlib.sha256(b"test").hexdigest()}):
            with patch("urllib.request.urlopen", return_value=io.BytesIO(b"test")) as get:
                for _ in range(2):
                    checkpoints.download("test.pt", Path(tmp))
                self.assertEqual(get.call_count, 1)

if __name__ == "__main__":
    unittest.main()
