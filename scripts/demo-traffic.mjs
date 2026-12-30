#!/usr/bin/env node
// Fills a fresh audit log with a realistic minute of traffic, so the console's
// Audit log and Overview have something to show. Every call here is one a real
// user could make: the refusals and the previews are the point, not noise.
//
//   node scripts/demo-traffic.mjs --admin KEY --wh KEY --hr KEY --rep KEY
//
// Keys are printed once, on the server's first run against a database.

const args = Object.fromEntries(
  process.argv.slice(2).reduce((pairs, value, i, all) =>
    value.startsWith("--") ? [...pairs, [value.slice(2), all[i + 1]]] : pairs, []),
);
const url = args.url ?? "http://localhost:5280/";
const keys = { admin: args.admin, "wh.manager": args.wh, "hr.manager": args.hr, "sales.rep": args.rep };

const missing = Object.entries(keys).filter(([, v]) => !v).map(([k]) => k);
if (missing.length) {
  console.error(`Missing a key for: ${missing.join(", ")}\n`);
  console.error("Usage: node scripts/demo-traffic.mjs --admin KEY --wh KEY --hr KEY --rep KEY");
  process.exit(1);
}

async function callTool(key, name, args = {}) {
  let response;
  try {
    response = await fetch(url, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        // Streamable HTTP replies as an event stream; both types must be offered.
        Accept: "application/json, text/event-stream",
        "X-Api-Key": key,
        "MCP-Protocol-Version": "2025-06-18",
      },
      body: JSON.stringify({
        jsonrpc: "2.0", id: 1, method: "tools/call",
        params: { name, arguments: args },
      }),
    });
  } catch (cause) {
    // Nothing is listening. A stack trace here tells the reader nothing they can act on.
    console.error(`\n  Could not reach the server at ${url}`);
    console.error("  Start it first, in another terminal:\n");
    console.error("      dotnet run --project ./src/ErpMcp.Server\n");
    console.error("  Then run this again. If it is running on another port, pass --url.\n");
    process.exit(1);
  }
  if (response.status === 401) {
    console.error(`\n  The server refused the key for ${name}.`);
    console.error("  Keys change whenever erp.db is recreated; copy the four the server printed.\n");
    process.exit(1);
  }
  const text = await response.text();
  const line = text.split("\n").filter((l) => l.startsWith("data:")).pop();
  const json = JSON.parse(line ? line.slice(5).trim() : text);
  if (json.error) return { outcome: "Refused", detail: json.error.message };
  if (json.result?.isError) return { outcome: "Refused", detail: json.result.content?.[0]?.text ?? "" };
  return { outcome: "Success", data: json.result?.structuredContent ?? {} };
}

// Ordered so the log reads like a working morning rather than a test run.
const script = [
  ["admin",      "search_products",      { query: "steel", limit: 5 },                                   "admin browses the catalogue"],
  ["wh.manager", "get_stock_levels",     { limit: 20 },                                                  "warehouse manager checks stock"],
  ["sales.rep",  "search_products",      { query: "cable", limit: 5 },                                   "sales rep searches - cost price masked"],
  ["sales.rep",  "list_sales_orders",    { limit: 10 },                                                  "sales rep lists their own orders"],
  ["hr.manager", "list_employees",       { limit: 10 },                                                  "HR lists employees"],
  ["sales.rep",  "list_employees",       { limit: 5 },                                                   "REFUSED: sales rep has no HR permission"],
  ["wh.manager", "list_purchase_orders", { limit: 10 },                                                  "warehouse manager reviews POs"],
  ["hr.manager", "list_leave_requests",  { limit: 10 },                                                  "HR reviews leave"],
  ["wh.manager", "adjust_stock",         { productId: 1, warehouseCode: "WH1", quantityDelta: 12, reason: "cycle count" }, "PREVIEW ONLY: nothing written"],
  ["wh.manager", "adjust_stock",         { productId: 1, warehouseCode: "WH1", quantityDelta: 12, reason: "cycle count", confirm: true }, "CONFIRMED: now written"],
  ["sales.rep",  "get_sales_summary",    { limit: 5 },                                                   "sales rep sees their own totals"],
  ["hr.manager", "get_stock_levels",     { limit: 5 },                                                   "REFUSED: HR has no inventory permission"],
  ["admin",      "get_audit_log",        { limit: 10 },                                                  "admin reads the trail"],
];

console.log(`\n  Sending ${script.length} calls to ${url}\n`);
let ok = 0, refused = 0;
for (const [user, tool, toolArgs, note] of script) {
  const { outcome, detail } = await callTool(keys[user], tool, toolArgs);
  outcome === "Success" ? ok++ : refused++;
  const mark = outcome === "Success" ? "  ok  " : " ref  ";
  console.log(`${mark}${user.padEnd(11)} ${tool.padEnd(21)} ${note}`);
  if (detail) console.log(`       ${detail.slice(0, 96)}`);
  await new Promise((r) => setTimeout(r, 120));
}
console.log(`\n  ${ok} succeeded, ${refused} refused. Open the console - Audit log and Overview now have data.\n`);
