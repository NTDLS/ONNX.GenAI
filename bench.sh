#!/bin/bash
# usage: bench.sh model threads
cd "$(dirname "$0")/LocalAI.Server"
LocalAI__IntraOpThreads=$2 ./bin/Debug/net10.0/LocalAI.Server.exe --urls http://localhost:5199 > ../bench_$2.log 2>&1 &
PID=$!
for i in $(seq 1 30); do curl -s localhost:5199/v1/models >/dev/null && break; sleep 1; done
curl -s -X POST localhost:5199/api/models/$1/load >/dev/null
for run in 1 2; do
curl -s localhost:5199/v1/chat/completions -H "Content-Type: application/json" -d "{\"model\":\"$1\",\"messages\":[{\"role\":\"user\",\"content\":\"Write a long story about a dragon.\"}],\"temperature\":0,\"max_tokens\":120,\"enable_thinking\":false}" | python -c "import json,sys; d=json.load(sys.stdin); print('threads=$2', d['timings'], d['usage']['completion_tokens'])"
done
kill $PID
