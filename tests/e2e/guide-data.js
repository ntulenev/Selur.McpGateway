// Fixed examples for documentation. Nothing in this module ships with the host.
const assignments = [
  ["build-assistant", "development", "CORE"],
  ["docs-indexer", "research", "DOCS"],
  ["incident-triage", "operations", "OPS"],
  ["release-bot", "development", "APP"],
  ["release-bot", "reporting", "CORE"],
  ["sprint-reporter", "reporting", "CORE"],
].map(([agent, role, project]) => ({ agent, role, project }));

const tools = [
  ["git", "compare", "Compare two branches in a repository.", ["base", "head"]],
  ["git", "pull_requests", "List open pull requests."],
  ["jira", "read", "Read project issues and their current status."],
  ["jira", "transition", "Change the status of an issue.", ["status"]],
  ["wiki", "publish", "Publish a reviewed page.", ["page"]],
  ["wiki", "search", "Search the project knowledge base.", ["query"]],
].map(([source, tool, description, extras = []]) => ({
  source,
  tool,
  description,
  review: tool === "transition",
  parameters: ["project", ...extras],
  required: ["project", ...extras],
}));

const grants = [
  ["development", "git", "compare", ["base", "main"], ["head"]],
  ["development", "git", "pull_requests"],
  ["development", "jira", "read"],
  ["development", "jira", "transition", ["status", "In progress", "Done"]],
  ["operations", "jira", "read"],
  ["operations", "wiki", "search", ["query"]],
  ["reporting", "git", "pull_requests"],
  ["reporting", "jira", "read"],
  ["research", "wiki", "search", ["query"]],
].map(([role, source, tool, ...rules]) => ({
  role,
  source,
  tool,
  rules: rules.map(([name, ...values]) => ({ name, values })),
}));

export const directory = {
  budgets: [{ name: "release-bot", limit: 60, used: 8 }],
  capacity: [{ name: "jira", limit: 8, used: 2 }],
  agents: [...new Set(assignments.map((a) => a.agent)), "support-agent"],
  assignments,
  tools,
  grants,
  services: ["git", "jira", "wiki"].map((source) => ({
    source,
    endpoint: "https://" + source + ".example.com/mcp",
  })),
};

export const entries = [
  ["sprint-reporter", "jira__read", "Succeeded", 11.92],
  ["docs-indexer", "wiki__publish", "Denied", 0.48],
  ["incident-triage", "wiki__search", "Succeeded", 23.15],
  ["release-bot", "jira__transition", "Succeeded", 16.83],
  ["build-assistant", "git__compare", "Failed", 1250.39],
  ["sprint-reporter", "jira__transition", "Denied", 0.52],
  ["release-bot", "git__pull_requests", "Succeeded", 9.43],
  ["incident-triage", "jira__read", "Succeeded", 14.95],
  ["build-assistant", "jira__transition", "Denied", 0.37],
].map(([agent, tool, outcome, milliseconds], index) => ({
  agent,
  tool,
  outcome,
  allowed: outcome !== "Denied",
  milliseconds,
  timestamp: new Date(
    Date.UTC(2026, 11, 27, 9, 38, 12 - index * 47),
  ).toISOString(),
}));

const target = "development/jira__transition";
const change = {
  target,
  tool: { qualified: "jira__transition" },
  key: "grant/" + target,
  enabled: true,
  summary: "Enable " + target + ' · status = ["Done"]',
};
const expected = {
  point: { edit: change },
  contract: { review: true, projection: [] },
};
const baseline = { name: "release-policy", version: 2, revision: 41 };
export const operations = {
  "proposals/inbox": [
    {
      id: "sample",
      title: "Limit transitions to Done",
      version: 2,
      author: "inga",
      status: "Submitted",
      updated: "2026-12-27T09:38:00Z",
      plan: {
        source: "Baseline release-policy v2",
        revision: 44,
        edits: [change],
      },
      submission: {
        revision: 44,
        until: "2026-12-27T09:48:00Z",
        impact: [
          "Changes · release-bot / APP / jira__transition",
          "Changes · build-assistant / CORE / jira__transition",
        ],
        approvals: [],
        checks: [
          {
            name: "transition-scope",
            version: 3,
            passed: true,
            results: [
              {
                agent: "build-assistant",
                tool: "jira__transition",
                before: "Require review",
                after: "Deny",
                expected: "Deny",
              },
            ],
          },
        ],
      },
    },
  ],
  baselines: [{ ...baseline, author: "inga", role: "development" }],
  "baselines/release-policy/2": {
    baseline: {
      ...baseline,
      role: { value: "development" },
      entries: [
        expected,
        ...["git__compare", "git__pull_requests", "jira__read"].map((name) => ({
          point: { edit: { summary: "Enable development/" + name } },
          contract: { review: false, projection: [] },
        })),
      ],
    },
    revision: 44,
    current: true,
    differences: [
      {
        kind: "Broadened",
        observed: {
          registration: "synthetic",
          edit: {
            ...change,
            summary: "Enable " + target + ' · status = ["In progress","Done"]',
          },
        },
        expected,
        review: true,
        projection: [],
        actor: "inga",
        revision: 43,
        canCorrect: true,
      },
    ],
  },
  operators: [
    { name: "inga", permission: "Administrator" },
    { name: "ops-watch", permission: "ReadOnly" },
    { name: "sigrun", permission: "Reviewer" },
  ],
  changes: [
    ["inga", "Require approval", "jira__transition"],
    ["inga", "Grant", "development/jira__transition"],
    ["inga", "Assign", "release-bot/APP/development"],
    ["@bootstrap", "Create Administrator", "inga"],
  ].map(([actor, action, target], i) => ({
    actor,
    action,
    target,
    at: new Date(Date.UTC(2026, 11, 27, 9, 30 - i * 4)).toISOString(),
  })),
  approvals: [
    ["release-bot", "APP", "Waiting", null, null],
    ["build-assistant", "CORE", "Rejected", "sigrun", "Outside scope"],
    ["release-bot", "APP", "Consumed", "sigrun", "Verified"],
  ].map(([agent, project, status, reviewer, reason], index) => ({
    agent,
    project,
    status,
    reviewer,
    reason,
    tool: "jira__transition",
    fields: "project, status",
    id: [
      "607cc0f075e74b37b0ede0d89ce01f21",
      "a49fba83f3614886a1a77117024ea947",
      "58e4dad6055b46bb9d20062dab100ff0",
    ][index],
    expires: new Date(Date.UTC(2026, 11, 27, 9, 48 - index * 13)).toISOString(),
  })),
  deliveries: { enabled: true, scheduled: 1, retrying: 1, exhausted: 0 },
  metrics: [
    { source: "git", calls: 165, failures: 1, averageMs: 41.78 },
    { source: "jira", calls: 480, failures: 6, averageMs: 18.37 },
    { source: "wiki", calls: 305, failures: 0, averageMs: 12.81 },
  ],
};

export const standingAccess = {
  revision: 42,
  from: "2026-11-27T09:45:00Z",
  through: "2026-12-27T09:45:00Z",
  coverageSince: "2026-12-01T00:00:00Z",
  complete: false,
  hasUnattributed: false,
  entries: [
    ...assignments.map((a) => [
      "Assignment",
      [a.agent, a.role, a.project].join("/"),
    ]),
    ...grants.map((g) => ["Grant", g.role + "/" + g.source + "__" + g.tool]),
  ].map(([kind, target], i) => {
    const count = [42, 78, 2, 18, 0, 45, 11, 7, 34, 8, 1, 1, 14, 31, 78][i];
    return {
      kind,
      target,
      version: (i + 1).toString(16).padStart(32, "0"),
      expires: i === 1 ? "2027-01-08T17:00:00Z" : null,
      effective: true,
      usage: {
        count,
        lastUsed: count
          ? entries[[4, 2, 2, 3, null, 0, 4, 6, 7, 3, 7, 2, 8, 0, 2][i]]
              .timestamp
          : null,
      },
    };
  }),
};
