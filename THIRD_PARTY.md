# Dependencies

The Windows build includes runtime components supplied by the following Microsoft packages. See the licenses directory in the Windows ZIP for their terms and notices. These components retain their own licenses.

- Microsoft.NETCore.App.Runtime.win-x64 8.0.34
- Microsoft.WindowsAppSDK 1.6.250602001
- Microsoft.Web.WebView2 1.0.2651.64
- Microsoft.Windows.SDK.NET.Ref 10.0.19041.56 and WinRT support files. [Windows SDK terms](https://aka.ms/WinSDKLicenseURL)

Python 3.12, PyTorch, torchaudio, NumPy, SoundFile, their dependencies and optional FFmpeg are not included in the archives. Setup uses pip to install the Python packages into a private environment. The DeFormer weights are downloaded separately on request. See NOTICE.md and LICENSE for DeFormer attribution.

Stem audition uses NAudio.Core and NAudio.Wasapi 2.2.1 by Mark Heath. See NAudio-LICENSE.txt for the MIT license.
