"""Static asset adapter for the original UnitPipeline. No edits to the installed workflow."""
import argparse, json, os, socket, subprocess, sys, time
from contextlib import contextmanager
from pathlib import Path
from types import SimpleNamespace

here = Path(__file__).resolve().parent
work = here.parents[1]/'Logs'/'Props'
refs = here/'Sheets'
args = argparse.ArgumentParser()
args.add_argument('pipeline', type=Path)
args.add_argument('names', nargs='*')
args.add_argument('--comfy', type=Path, default=Path('F:/Other/ComfyUI_windows_portable'))
opt = args.parse_args()
sys.path.insert(0, str(opt.pipeline/'tools'))
import pipeline as kit
kit.verify()
work.mkdir(parents=True, exist_ok=True)
base = kit.workflow

@contextmanager
def server():
    # A private offline server amortizes model loads across all assets.
    with socket.socket() as sock:
        sock.bind(('127.0.0.1',0))
        port = sock.getsockname()[1]
    folder = work/('local-'+str(port))
    cmd = [str(opt.comfy/'python_embeded/python.exe'),'-s',str(opt.comfy/'ComfyUI/main.py'),
        '--listen','127.0.0.1','--port',str(port),'--offline','--disable-all-custom-nodes','--disable-auto-launch']
    for k in ['user','temp','input','output']:
        path = folder/k
        path.mkdir(parents=True,exist_ok=True)
        cmd.extend(['--'+k+'-directory',str(path)])
    with (folder/'server.log').open('wb') as log:
        child = subprocess.Popen(cmd,stdout=log,stderr=subprocess.STDOUT,env=dict(os.environ,PYTHONDONTWRITEBYTECODE='1'),
            creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
        try:
            for _ in range(180):
                if child.poll() is not None: raise RuntimeError('ComfyUI startup failed: '+str(folder))
                try:
                    if kit.fetch(port,'system_stats',timeout=2): break
                except OSError: time.sleep(1)
            else: raise TimeoutError(str(folder))
            yield port
        finally:
            if child.poll() is None:
                child.terminate()
                try: child.wait(timeout=20)
                except subprocess.TimeoutExpired: child.kill(); child.wait()

def workflow(row, quality, seed):
    graph = base(quality,seed)
    # Import one cell from the input reference sheet before the background removal pass.
    x,y,w,h = row['cell']
    graph['610']={'class_type':'ImageCrop','inputs':{'image':['122',0],'x':x,'y':y,'width':w,'height':h}}
    graph['312']['inputs']['images']=['610',0]
    graph['192']['inputs']['image']=['610',0]
    return graph

def run(name,row,port):
    sheet = refs/row['sheet']
    folder = work/name
    folder.mkdir(exist_ok=True)
    report = dict(name=name,input_sha256=kit.sha(sheet),cell=row['cell'])
    job = SimpleNamespace(input=sheet,quality='draft',seed=row.get('seed',42),refresh=False,port=port,start_comfy=None)
    kit.workflow=lambda quality,seed: workflow(row,quality,seed)
    start = time.monotonic()
    try:
        path=kit.cached_source(job,folder,report)
        report.update(status='GLB',sha=kit.sha(path),seconds=round(time.monotonic()-start,1))
    except Exception as e:
        report.update(status='FAILED',error=str(e))
    kit.write(folder/'report.json',report)
    print(name,report['status'],report.get('seconds',report.get('error')),flush=True)
    return report['status']=='GLB'

jobs = kit.read(here/'catalog.json')
with server() as port:
    results=[run(name,jobs[name],port) for name in (opt.names or list(jobs))]
if not all(results): sys.exit(1)
