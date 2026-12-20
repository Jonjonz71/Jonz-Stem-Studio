"""Read bounded blocks and print a display-only peak envelope."""
import sys
import soundfile as sf
import numpy as np

def envelope(path):
    with sf.SoundFile(path) as f:
        if not len(f): raise ValueError("Empty audio")
        step=(len(f)+239)//240
        print(f"{len(f)/f.samplerate:.1f} s | {f.samplerate} Hz | {f.channels} ch")
        values=[]
        for block in f.blocks(blocksize=step,dtype="float32"):
            values.append(int(1000*min(1,float(np.max(np.abs(block))))))
        print(" ".join(map(str,values)))

        print(round(len(f)*1000/f.samplerate))

if __name__=="__main__":
    if len(sys.argv)==2:
        envelope(sys.argv[1])
    else:
        import subprocess,tempfile
        from pathlib import Path
        with tempfile.TemporaryDirectory() as folder:
            wav=Path(folder)/"preview.wav"
            subprocess.run([sys.argv[2],"-nostdin","-loglevel","error","-i",sys.argv[1],
                            "-vn","-c:a","pcm_f32le",str(wav)],check=True)
            envelope(wav)
