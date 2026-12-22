// End-to-end check of the MCP server with a real app: Calculator, 12 x 34.
import { spawn } from "node:child_process";
import { createInterface } from "node:readline";
const p = spawn(process.argv[2], ["mcp"], { stdio: ["pipe", "pipe", "inherit"] });
const wait = new Map(); let n = 0;
createInterface({ input: p.stdout }).on("line", (l) => { const m = JSON.parse(l); wait.get(m.id)?.(m); });
const rpc = (method, params) => new Promise((r) => { const id = ++n; wait.set(id, r); p.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n"); });
const call = async (name, args) => {
  const t = performance.now(), m = await rpc("tools/call", { name, arguments: args });
  const text = m.result.content[0].text;
  console.log(`--- ${name} ${JSON.stringify(args).slice(0, 90)}  ${Math.round(performance.now() - t)} ms, images ${m.result.content.length - 1}`);
  return text;
};
const t = performance.now(), init = await rpc("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "smoke", version: "1" } });
console.log("initialize", Math.round(performance.now() - t), "ms", init.result.serverInfo.name, (await rpc("tools/list", {})).result.tools.map((x) => x.name).join(","));
let s = await call("act", { commands: 'open "Calcolatrice"\nwait 700' });
console.log(s.slice(0, 1500));
s = await call("act", { commands: 'key esc\ntype "12*34="', screenshot: true });
console.log(s.slice(0, 900));
const ok = /408/.test(s);
if (/Calcolatrice|Calculator/.test(s.split("\n").find((l) => l.startsWith("Window:")) ?? "")) await call("act", { commands: "key alt+f4" });
console.log(ok ? "PASS 408" : "FAIL");
p.stdin.end(); setTimeout(() => process.exit(ok ? 0 : 1), 500);
