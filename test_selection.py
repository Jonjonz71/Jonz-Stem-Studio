import os
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import numpy as np
import soundfile as sf
from engine import read_selection


class SelectionTests(unittest.TestCase):
    def test_range(self):
        with TemporaryDirectory() as tmp, patch.dict(os.environ):
            for ext in ("wav","flac"):
                path=Path(tmp)/("audio."+ext)
                sf.write(path,np.linspace(-1,1,88202).reshape(-1,2),44100)
                original=path.read_bytes()
                expected=sf.read(path,dtype="float32")[0]
                for bounds,stop in [("100,500",22050),("100,1000",44101)]:
                    os.environ["JONZ_RANGE_MS"]=bounds
                    actual,sr=read_selection(path)
                    self.assertEqual(sr,44100)
                    np.testing.assert_array_equal(actual.numpy().T,expected[4410:stop])
                for bad in ("-1,100","10,10","500,100","0,2000"):
                    os.environ["JONZ_RANGE_MS"]=bad
                    with self.assertRaises(ValueError):
                        read_selection(path)
                self.assertEqual(path.read_bytes(),original)
