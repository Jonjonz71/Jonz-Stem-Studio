"""Per-folder Windows setup. No changes to system Python or the PATH."""
from pathlib import Path
import shutil, tempfile
import subprocess
import sys
from checkpoints import ROOT, download

def run(*args):
    subprocess.run(args, check=True, cwd=ROOT)

def setup():
    print("Jonz Stem Studio 0.1 Beta 6 | Windows x64")
    print("DeFormer code and models by Meta and affiliates. Noncommercial use only.")
    print("Read LICENSE and NOTICE.md. https://creativecommons.org/licenses/by-nc/4.0/")
    print("Setup uses PyTorch, PyPI and Hugging Face. Source builds also use NuGet.")
    print("Allow several GB for downloads and installation. Your audio stays on your PC.")
    if input("Continue for noncommercial use? Type YES to proceed: ").strip() != "YES":
        print("Cancelled before installation.")
        return
    with tempfile.TemporaryFile(dir=ROOT):
        pass
    free = shutil.disk_usage(ROOT).free/2**30
    print(f"Available space: {free:.1f} GiB. Allow extra room for the package cache and exports.")
    if free < 8:
        raise SystemExit("Please free at least 8 GiB in this location for setup.")
    choices = {"1": ["deformer_s.pt"], "2": ["deformer_m.pt"], "3": ["deformer_s.pt","deformer_m.pt"]}
    choice = input("Models: 1 Small (default), 2 Medium, 3 Both: ").strip() or "1"
    if choice not in choices:
        raise SystemExit("Select 1, 2 or 3.")
    exe = ROOT / "app" / "JonzStemStudio.exe"
    if not exe.is_file():
        if not (ROOT/"DeFormerApp/DeFormerApp.csproj").is_file():
            raise SystemExit("Application missing. Extract the complete Windows zip again.")
        user_sdk = Path.home()/".dotnet"/"dotnet.exe"
        sdk = str(user_sdk) if user_sdk.exists() else "dotnet"
        run(sdk, "publish", "DeFormerApp/DeFormerApp.csproj", "-p:Platform=x64", "-c", "Release", "-o", "app")
    if not exe.exists():
        raise SystemExit("Windows build missing. Check the .NET 8 SDK.")
    env = ROOT/".venv"
    python = env/"Scripts"/"python.exe"
    if not python.exists():
        run(sys.executable,"-m","venv",env)
    run(python,"-m","pip","install","torch==2.11.0+cu128","torchaudio==2.11.0+cu128","--index-url","https://download.pytorch.org/whl/cu128")
    run(python,"-m","pip","install","numpy==2.5.5","soundfile==0.14.0")
    run(python,"-c","import torch,torchaudio,soundfile,deformer")
    run(python,"engine.py","--probe")
    for name in choices[choice]:
        download(name, ROOT/"models")
    if input("Create a desktop shortcut? [Y/n] ").strip().lower() not in ("n","no"):
        run("powershell.exe","-NoProfile","-NonInteractive","-Command", """
        $ErrorActionPreference='Stop'
        $file=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Jonz Stem Studio.lnk'
        $target=(Resolve-Path 'app/JonzStemStudio.exe').Path
        $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($file)
        if ((Test-Path $file) -and $shortcut.TargetPath -ne $target) {Write-Host 'Existing shortcut left unchanged.'}
        else {$shortcut.TargetPath=$target; $shortcut.WorkingDirectory=(Get-Location).Path; $shortcut.IconLocation="$target,0"; $shortcut.Save()}
        """)
    print("Ready. Open the shortcut or", exe)

if __name__ == "__main__":
    try:
        setup()
    except (OSError,ValueError,subprocess.CalledProcessError) as e:
        sys.exit(f"Setup failed. {e}")
