"""Score repeatable, manually judged search runs. No model downloads or network.
Labels CSV: query,asset_id,relevant (0/1). Result CSV: engine,query,asset_id,rank.
Unjudged hits are reported, not silently counted as irrelevant.
"""
import argparse
import csv
from collections import defaultdict

def evaluate(labels, runs, k=20):
    truth = defaultdict(dict)
    for row in labels:
        truth[row["query"]][row["asset_id"]] = row["relevant"] == "1"
    by_run = defaultdict(list)
    for row in runs:
        by_run[row["engine"], row["query"]].append((int(row["rank"]), row["asset_id"]))
    for (engine, query), results in sorted(by_run.items()):
        judged = truth.get(query, {})
        unique = list(dict.fromkeys(asset for _, asset in sorted(results)))
        top = unique[:k]
        top_judged = [judged[asset] for asset in top if asset in judged]
        positives = sum(judged.values())
        retrieved = sum(judged.get(asset, False) for asset in unique[:100])
        yield engine, query, sum(top_judged), len(top_judged), len(top)-len(top_judged), retrieved, positives

if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("labels")
    p.add_argument("results")
    p.add_argument("--k", type=int, default=20)
    args = p.parse_args()
    with open(args.labels, encoding="utf-8-sig", newline="") as a, open(args.results, encoding="utf-8-sig", newline="") as b:
        for engine, query, relevant, judged, unjudged, found, total in evaluate(csv.DictReader(a), csv.DictReader(b), args.k):
            print(f"{engine} | {query}: judged precision {relevant}/{judged}, unjudged top hits {unjudged}, judged recall@100 {found}/{total}")
