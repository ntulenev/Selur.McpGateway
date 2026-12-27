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
