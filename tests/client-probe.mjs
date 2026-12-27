import { strict as assert } from "node:assert";
import { spawn } from "node:child_process";
import { createInterface } from "node:readline";
import { writeFile, mkdir } from "node:fs/promises";
import { resolve, join } from "node:path";
import { once } from "node:events";
import { setTimeout as sleep } from "node:timers/promises";
export async function probe({ url, bearer, admin, bind, calls, base }) {
  const home = join(base, "codex");
  await mkdir(home);
  const env = { ...process.env, CODEX_HOME: home, SELUR_AGENT_TOKEN: bearer };
  const inspect = async (method) => {
    const proc = spawn(
      "dotnet",
      [
        resolve("artifacts/pilot/selkie/bin/Release/net10.0/Probe.dll"),
        "MCP " + method,
        url,
      ],
      { env, cwd: base, windowsHide: true },
    );
    let out = "",
      error = "";
    proc.stdout.on("data", (s) => (out += s));
    proc.stderr.on("data", (s) => (error += s));
    const [code] = await once(proc, "exit");
    if (code) throw Error(error.replaceAll(bearer, "***").slice(0, 400));
    return JSON.parse(out);
  };
  assert.equal((await inspect("list")).tools.length, 2);
  assert.equal((await inspect("call")).content[0].text, "read CORE");
  console.log("Selkie inventory and call passed");
  await writeFile(
    join(home, "config.toml"),
    '[mcp_servers.selur]\nurl = "' +
      url +
      '"\nbearer_token_env_var = "SELUR_AGENT_TOKEN"\n',
  );
  const app = spawn("codex", ["app-server", "--listen", "stdio://"], {
    cwd: base,
    env,
    windowsHide: true,
  });
  const closed = once(app, "close");
  app.stderr.resume();
  const send = (value) => app.stdin.write(JSON.stringify(value) + "\n");
  let sequence = 0;
  const pending = new Map();
  createInterface({ input: app.stdout }).on("line", (line) => {
    const msg = JSON.parse(line);
    if (pending.has(msg.id)) {
      pending.get(msg.id)(msg);
      pending.delete(msg.id);
    }
  });
  const rpc = (method, params) =>
    new Promise((resolve, reject) => {
      const id = ++sequence;
      const timer = setTimeout(() => reject(Error("Timeout " + method)), 25000);
      pending.set(id, (msg) => {
        clearTimeout(timer);
        if (msg.error)
          reject(
            Error(
              method +
                " " +
                msg.error.message.replaceAll(bearer, "***").slice(0, 280),
            ),
          );
        else resolve(msg.result);
      });
      send({ id, method, params });
    });
  try {
    await rpc("initialize", {
      clientInfo: { name: "selur_probe", version: "1.0.0" },
      capabilities: { experimentalApi: true },
    });
    send({ method: "initialized" });
    const session = await rpc("thread/start", { ephemeral: true, cwd: base });
    const threadId = session.thread.id;
    const list = () =>
      rpc("mcpServerStatus/list", { threadId, detail: "toolsAndAuthOnly" });
    let inventory;
    for (let i = 0; i < 15; i++) {
      inventory = (await list()).data.find((s) => s.name === "selur");
      if (inventory?.tools?.jira__read) break;
      await sleep(350);
    }
    assert.ok(inventory?.tools?.jira__read, "Codex discovery");
    const call = () =>
      rpc("mcpServer/tool/call", {
        threadId,
        server: "selur",
        tool: "jira__read",
        arguments: { project: "CORE" },
      });
    assert.equal((await call()).content[0].text, "read CORE");
    console.log("Codex inventory and call passed");
    await admin("revoke", bind);
    const before = calls();
    assert.equal((await inspect("list")).tools.length, 0);
    const denied = await call();
    assert.ok(denied.isError);
    assert.equal(calls(), before);
    console.log(
      "Selkie rediscovery, Codex cached direct denial, zero downstream calls passed",
    );
  } finally {
    app.stdin.end();
    const fallback = setTimeout(() => app.kill(), 3000);
    try {
      await closed;
    } finally {
      clearTimeout(fallback);
    }
  }
}
