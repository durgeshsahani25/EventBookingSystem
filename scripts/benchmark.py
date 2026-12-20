"""Matched burst test; launches one concurrent request per distinct customer."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from pathlib import Path
from threading import Barrier
from time import perf_counter
import math
import platform
from api_client import *

parser = argparse.ArgumentParser()
parser.add_argument("--levels", default="1,2,5,10,25,50,100,200")
parser.add_argument("--repeats", type=int, default=1)
parser.add_argument("--timeout", type=int, default=30)
parser.add_argument("--output", default="results/benchmark.json")
args = parser.parse_args()
levels = [int(n) for n in args.levels.split(",")]
if not levels or min(levels) < 1 or max(levels) > 500 or not 1 <= args.repeats <= 5:
    raise ValueError("Levels must be 1-500, repeats 1-5")
health = expect(call("GET", "/api/health"), 200)
org = token(register("Organizer"))
print(f"Target {BASE_URL}; preparing {max(levels)} distinct customers outside timed section.", flush=True)
with ThreadPoolExecutor(max_workers=8) as setup:
    customers = list(setup.map(lambda _: token(register("Customer")), range(max(levels))))

def trial(mode, concurrency, round_no):
    event = create_event(org, concurrency + 10, True, f"Benchmark {mode} {concurrency} trial {round_no}")
    gate = Barrier(concurrency + 1)
    def request(i):
        gate.wait(timeout=30)
        started = perf_counter()
        try:
            status, data = book(customers[i], event["id"], baseline=mode=="baseline", timeout=args.timeout)
            return status, data.get("error", {}).get("code", str(status)), (perf_counter()-started)*1000
        except Exception as error:
            return 0, type(error).__name__+":"+str(error)[:150], (perf_counter()-started)*1000
    with ThreadPoolExecutor(max_workers=concurrency) as pool:
        futures = [pool.submit(request, i) for i in range(concurrency)]
        started = perf_counter()
        gate.wait(timeout=30)
        observations = [future.result() for future in futures]
        elapsed = perf_counter()-started
    ok = sum(status == 201 for status,_,_ in observations)
    errors = {}
    for status, code, _ in observations:
        if status != 201:
            errors[code] = errors.get(code, 0)+1
    p95 = sorted(ms for _,_,ms in observations)[math.ceil(concurrency*.95)-1]
    stock = expect(call("GET", f"/api/events/{event['id']}"), 200)["event"]
    assert ok <= stock["sold"] <= stock["capacity"], (ok, stock)
    row = {"mode":mode, "concurrency":concurrency,"round":round_no,"successes":ok,"dropped":concurrency-ok,
           "errors":errors,"p95Ms":round(p95,1),"seconds":round(elapsed,3),"successfulRps":round(ok/elapsed,1),
           "sold":stock["sold"],"capacity":stock["capacity"],"eventId":event["id"]}
    # Test one post-booking event update; count its one-per-customer outbox jobs. Not a concurrent update stress test.
    t = perf_counter()
    status, response = update(org, event["id"], stock["version"], venue="Updated benchmark venue")
    row["eventUpdateHttpStatus"] = status
    row["eventUpdateMs"] = round((perf_counter()-t)*1000,1)
    if status == 200:
        total = 0
        offset = 0
        while True:
            jobs = expect(call("GET", f"/api/jobs?limit=100&offset={offset}", org),200)["jobs"]
            total += sum(j["eventId"] == event["id"] and j["type"] == "EventUpdate" for j in jobs)
            if len(jobs) < 100: break
            offset += 100
        row["eventUpdateNotificationJobs"] = total
        assert total == stock["sold"]
    print(json.dumps(row), flush=True)
    return row

rows = []
for r in range(1,args.repeats+1):
    for n in levels:
        for mode in (["baseline","optimized"] if r%2 else ["optimized","baseline"]):
            rows.append(trial(mode,n,r))
summary = []
for mode in ["baseline","optimized"]:
    matching = [r for r in rows if r["mode"] == mode]
    first = min((r["concurrency"] for r in matching if r["dropped"]), default=None)
    success = max((n for n in levels if all(not r["dropped"] for r in matching if r["concurrency"] == n)), default=None)
    slo = max((n for n in levels if all(not r["dropped"] and r["p95Ms"] <= 1000 for r in matching if r["concurrency"] == n)), default=None)
    summary.append({"mode":mode,"firstObservedDropAt":first,"maxTestedZeroDrop":success,"maxTestedZeroDropP95Under1s":slo})
output = {"at":datetime.now(timezone.utc).isoformat(),"target":BASE_URL,"python":platform.python_version(),
          "framework":"ASP.NET Core / EF Core / Microsoft SQL Server","health":health,"levels":levels,
          "repeats":args.repeats,"timeoutSeconds":args.timeout,"rows":rows,"summary":summary}
path = Path(args.output)
path.parent.mkdir(parents=True,exist_ok=True)
path.write_text(json.dumps(output,indent=2)+"\n",encoding="utf-8")
print(json.dumps(summary,indent=2))
print(f"Saved {path}")
