"""Feed the mock service states through the shipping report parsers. Python 3.9+."""
import itertools
import os
from pathlib import Path
import subprocess
import sys

def check(ok, what):
    if not ok:
        raise ValueError(what)

if len(sys.argv) not in (2, 3):
    raise SystemExit("Usage: python tests/hbr_reports.py LOG_DIR [PATH_TO_AWK]")

root = Path(__file__).resolve().parents[1]
work = Path(sys.argv[1]).resolve()
awk = sys.argv[2] if len(sys.argv) == 3 else "awk"
script = (root/"mac/Verify.command").read_text("utf8")
marker = "/usr/sbin/ioreg -r -c HackbookRadeon -l -w0 -d 1 2>/dev/null | /usr/bin/awk '"
check(script.count(marker) == 1, "IORegistry parser not unique")
program = script.split(marker, 1)[1].split("'", 1)[0].strip()
check(program.startswith("function status(") and program.endswith("}"), "parser bounds")
keys = ("Library", "Graphics", "Display", "Board check")

def evaluate(args, text):
    result = subprocess.run([awk, *args], input=text.encode("utf8"), capture_output=True,
                            cwd=root/"mac/N24", env={**os.environ, "LC_ALL":"C"}, timeout=15)
    check(result.returncode == 0, "awk exited with error")
    return result.stdout.decode("utf8").replace("\r", "")

def cards(kind):
    expected = ("29759", "ready", "ready", "ready", "nothing to do")
    if kind == "recovery":
        expected = ("29759", "not loaded", "not loaded", "ready", "nothing to do")
    labels = "DP" if kind == "recovery" else "LGDP"
    orders = (''.join(seq) for seq in itertools.permutations(labels))
    wanted = set(itertools.product(("00","C1","C7","FF"), orders, ("early","late")))
    found = set()
    unique = set()
    src = (work/("Matrix-"+kind+"-orders.txt")).read_text("utf-8-sig")
    for line in src.splitlines():
        if not line.startswith("N24Mock|"):
            continue
        row = line.split("|")
        check(len(row) == 10 and row[1] == kind, "malformed mock record")
        case = tuple(row[2:5])
        check(case in wanted and case not in found, "unexpected or duplicate sequence")
        found.add(case)
        unique.add(tuple(row[5:]))
    check(found == wanted and unique == {expected}, "incomplete orders or changed state")
    check(src.rstrip().endswith(f"PASS {kind}: {len(wanted)} mock sequences. No hardware, real routing, display or Metal."), "missing exit record")
    props = unique.pop()
    print(f"PASS {kind}: {len(found)} service reports verified, one distinct final set")
    return "+-o Test  <class HackbookRadeon, mock>\n" + '"Card number" = ' + props[0] + "\n" + ''.join(
        f'"{k}" = "{v}"\n' for k,v in zip(keys,props[1:]))

def report(raw, required, ready=False):
    narrow = evaluate([program], raw)
    out = evaluate(["-f", "Summary.awk"], "CheckMode=quick\nio.github.gethackbook.radeon (0.2.2)\n"+narrow)
    check(required in out, "unexpected status: "+required)
    check(("驱动报告 743F 三个组件就绪" in out) == ready, "false device readiness")
    check("本次未运行计算" in out and "8 轮计算通过" not in out and "绘制和 921600 个像素回读通过" not in out,
          "status alone cannot establish Metal")
    check("private-field" not in out and "private-field" not in narrow, "unexpected raw value in output")

system, recovery = (cards(n) for n in ("system","recovery"))
report(system, "库 就绪    图形 就绪    显示 就绪    机型策略 无需变更", True)
report(system.replace("29759","0x743f"), "三个组件就绪", True)
report(recovery, "库 未载入    图形 未载入    显示 就绪    机型策略 无需变更")
report(system+recovery, "记录有冲突")
report(system.replace("29759","29760"), "记录有冲突")
report("", "未确认设备服务已绑定")
for key in keys[:3]:
    token = f'"{key}" = "ready"\n'
    report(system.replace(token,""), "未确认三个组件同时就绪")
    report(system+token, "未确认三个组件同时就绪")
    report(system.replace(token, token.replace("ready","private-field")), "异常或未知状态")
print("PASS 15 parser cases using the release AWK logic, including incomplete, duplicate and unexpected properties.")
print("Simulated service reports only. No actual driver admission, display, Metal or hardware test.")
