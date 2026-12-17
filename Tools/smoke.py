"""Sandbox CLI smoke test. Run in a disposable CI account."""
from pathlib import Path
import tempfile,subprocess,json,sys,os
import uuid
os.environ["OPTIVERF_SANDBOX_ID"]=uuid.uuid4().hex
cmd=sys.argv[1:]
def run(*a,code=0):
    p=subprocess.run([*cmd,*a,'--sandbox','--json'],capture_output=True,encoding='utf-8-sig')
    assert p.returncode==code,(a,p.stderr,p.stdout[:500])
    print("PASS",*a)
    return json.loads(p.stdout)
root=Path(__file__).resolve().parents[1]
pack=run("pack")
assert sum(p["writable"] for p in pack)==115
assert len(run("list"))==761
assert len(run("list","--pack","rust"))==5
assert run("plan","--profile","gaming")["plan"]["count"]==5
run("apply","--profile","gaming",code=2)
assert run("apply","--profile","gaming","--yes","--dry-run")["plan"]["count"]==5
assert run("apply","--profile","gaming","--yes")["transaction"]["status"]=="Applied"
assert run("apply","--profile","gaming","--yes")["transaction"]["status"]=="Unchanged"
assert run("detect","--id","gaming.mode")[0]["state"]=="Active"
assert run("rollback","--profile","gaming","--yes")[0]["status"]=="Restored"
run("pack","--import",str(root/"Examples/tweak.json"),"--yes")
run("profile","--import",str(root/"Examples/gaming.ovprofile.json"),"--yes")
assert run("plan","--profile","user.play")["plan"]["count"]==5
run("profile","--delete","user.play","--yes")
run("plan","--profile","bad",code=2)
assert run("plan","--profile","rust-competitive")["plan"]["reboot"]
run("apply","--pack","debloat","--yes",code=2)
run("apply","--profile","rust","--yes")
assert run("--safe-reset","--yes")[0]["status"]=="Restored"
with tempfile.TemporaryDirectory() as scratch:
    for folder,ms in [('A',10),('B',8)]:
        path=Path(scratch)/folder
        path.mkdir()
        for i in range(3):
            (path/f'{i}.csv').write_text('Application,FrameTime\n'+f'Test.exe,{ms}\n'*1000)
    result=run("measure","--a",str(Path(scratch)/"A"),"--b",str(Path(scratch)/"B"),"--out",scratch)
    assert result['verdict']=='Improved' and (Path(scratch)/'report.html').exists()
print("PASS CLI sandbox")
