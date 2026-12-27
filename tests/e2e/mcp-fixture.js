import { createServer } from "node:http";
import { randomUUID } from "node:crypto";

export async function startCatalog(extraFields = {}) {
  const key = randomUUID();
  const calls = [];
  const server = createServer(async (req, res) => {
    if (req.headers.authorization !== "Bearer " + key) {
      res.writeHead(401).end();
      return;
    }
    if (req.method !== "POST") {
      res.writeHead(405).end();
      return;
    }
    let body = "";
    for await (const chunk of req) body += chunk;
    const { id, method, params } = JSON.parse(body);
    if (id == null) {
      res.writeHead(202).end();
      return;
    }
    let result;
    if (method === "initialize")
      result = {
        protocolVersion: "2025-11-25",
        capabilities: { tools: {} },
        serverInfo: { name: "jira", version: "1.0.0" },
      };
    if (method === "tools/list")
      result = {
        tools: [
          {
            name: "transition",
            description: "Update status",
            inputSchema: {
              type: "object",
              properties: {
                project: { type: "string" },
                status: { type: "string" },
                ...extraFields,
              },
              required: ["project", "status"],
            },
          },
        ],
      };
    if (method === "tools/call") {
      calls.push(params);
      result = { content: [{ type: "text", text: "Done" }] };
    }
    res.writeHead(200, { "Content-Type": "application/json" }).end(
      JSON.stringify(
        result
          ? { jsonrpc: "2.0", id, result }
          : {
              jsonrpc: "2.0",
              id,
              error: { code: -32601, message: "Method not found" },
            },
      ),
    );
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  return { server, key, calls };
}
