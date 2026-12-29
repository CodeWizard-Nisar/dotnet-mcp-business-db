# Ninety seconds, on screen

A recording script. The point to land is that the rules are the server's, not the assistant's:
the same question from two people gets two different answers, and the console shows why.

## Before you start

```bash
dotnet run --project src/ErpMcp.Server
```

Copy the four demo keys from the first run. Then in a second terminal:

```bash
npm run dev --prefix dashboard
```

Add two entries to Claude Desktop, one per user, both pointing at the same database — the
configuration is in `docs/connecting.md`. Call one `erp-sales` and the other `erp-hr`, so the
switch between them is visible in the recording.

Open the console at <http://localhost:5173>, sign in with the admin key, and leave it on the
Permissions tab. Have Claude Desktop open beside it.

Record at 1440×900 or wider so the matrix fits without scrolling.

---

## 1 · The rules, before anything is asked — 10s

Start on the **Permissions** tab, already loaded.

> "This is what each role is allowed to do. It is not a document someone maintains — the server
> generates it from the rules it enforces."

Let the grid hold the screen. Move the pointer across the `search_products` row to the SalesRep
column so the hatched cell and the word `costPrice` under it are visible.

---

## 2 · The sales rep asks — 25s

Switch to Claude Desktop, with the `erp-sales` server selected.

> **"Which products are low in stock in warehouse 2?"**

It answers with products and quantities.

> **"What does product 14 cost us to buy?"**

It comes back without the figure — the field is there and empty, and the assistant says it is not
available to this user.

> "Same tool, same database. The cost price is withheld for this person, and the assistant is not
> deciding that — it never received the number."

---

## 3 · HR asks, and approves something — 25s

Switch to the `erp-hr` server.

> **"Who has leave pending next week?"**

A short list comes back.

> **"Approve Fatima's request — she has cover arranged."**

It replies with a preview: what would change, and that nothing has been written yet.

> "Writes are previewed first. The work really ran, inside a transaction that was rolled back, so
> those numbers are the actual result — not an estimate."

> **"Yes, confirm it."**

Now it is applied.

---

## 4 · All of it, in the log — 20s

Back to the console, on the **Audit log** tab. The rows from the last minute are already there —
it refreshes every ten seconds.

Point out the two users' calls interleaved, the `Denied` row from the sales rep's cost-price
question, and the `Preview only` row sitting just above the `Success` for the same tool.

Open **Details** on the approval.

> "Every call is recorded, refusals included, with the arguments as they were passed — minus
> anything that looked like a secret."

---

## 5 · Close on the shape — 10s

Switch to the architecture diagram in the README.

> "Two front doors, one set of rules. The assistant talks to the MCP endpoint, the console talks to
> a REST API, and both go through the same policy layer to the same database and the same audit
> log. Pointing this at Dynamics, Business One or your own SQL schema means replacing the data
> project and leaving the rest alone."

---

## If something goes wrong on the take

- **The assistant lists no tools.** The key in the client config is wrong, or the server is not
  running. `tools/list` through the Inspector will tell you which.
- **The sales rep sees a cost price.** You are connected as the admin — check which server entry
  is selected.
- **The audit log looks empty.** The console is pointed at a different database than the client;
  both must use the same `Data Source`.
