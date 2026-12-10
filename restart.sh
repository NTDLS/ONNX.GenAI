#!/bin/bash
# Stops the dev server this session started, rebuilds and starts it again in the background.
cd "$(dirname "$0")"
taskkill //IM LocalAI.Server.exe //F >/dev/null 2>&1
sleep 1
dotnet build LocalAI.Server 2>&1 | grep -E " error |Build succeeded" | sort -u
(cd LocalAI.Server && nohup ./bin/Debug/net10.0/LocalAI.Server.exe > ../server.log 2>&1 &)
for i in $(seq 1 30); do curl -s localhost:5124/v1/models >/dev/null && echo "server up" && break; sleep 1; done
