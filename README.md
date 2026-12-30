# dotnet-mcp-business-db

C# .NET MCP server that lets Claude and other AI assistants query a business database (orders,
inventory, employees) safely, with per-user access control, read-only SQL and audit logging.

---

Staff can ask an AI assistant about the business in plain language — *"which products are low in
stock in warehouse 2?"*, *"who has leave pending next week?"* — and get an answer drawn from the
live database. What each person gets back depends on who they are. A sales rep sees their own
orders and no cost prices; a warehouse manager sees their own warehouses; only HR sees salaries.
Nothing that changes data happens without being previewed and confirmed first, and every call,
allowed or refused, is written to an audit log you can read in the browser. The rules live in one
place on the server, so they hold however the assistant is connected and whatever it is asked.

![The permission matrix, generated from the policy the server enforces](docs/images/permission-matrix.png)

## How it fits together

```mermaid
flowchart TB
    subgraph clients["People and their tools"]
        desktop["Claude Desktop<br/>Claude Code<br/>MCP Inspector"]
        browser["Administrator<br/>in a browser"]
    end

    subgraph server["ErpMcp server (one process)"]
        mcp["MCP endpoint<br/>HTTP or stdio<br/>API key or JWT"]
        admin["Admin REST API<br/>/api/admin<br/>admin key only"]
        policy["Policy layer<br/>tools, columns, rows<br/>preview and confirm<br/>rate limit"]
        tools["13 tools<br/>+ whoami, schema"]
        ef["EF Core"]
    end

    db[("SQLite or<br/>SQL Server")]
    audit[("Audit log")]

    desktop -->|JSON-RPC| mcp
    browser -->|JSON over HTTPS| admin
    mcp --> policy
    admin --> policy
    policy --> tools
    tools --> ef
    ef --> db
    policy -.->|every call, refused included| audit
    admin -.->|reads| audit
    audit -.-> db
```

The two front doors share one policy layer. The console is not given its own copy of the rules; it
asks the same service the MCP endpoint asks, which is why the matrix it draws cannot drift from
what the server does.

## Who may do what

Generated from the policy at runtime — the table below is a snapshot of what the console shows.

| Tool | Admin | Warehouse manager | HR manager | Sales rep |
|---|:--:|:--:|:--:|:--:|
| `search_products` | yes | yes | — | cost price withheld |
| `get_stock_levels` | yes | own warehouses | — | yes |
| `adjust_stock` *(writes)* | yes | own warehouses | — | — |
| `list_purchase_orders` | yes | own warehouses | — | — |
| `create_purchase_order` *(writes)* | yes | own warehouses | — | — |
| `list_sales_orders` | yes | — | — | own orders |
| `get_sales_order` | yes | — | — | own orders |
| `get_sales_summary` | yes | — | — | own orders |
| `list_employees` | yes | — | yes | — |
| `get_employee` | yes | — | yes | — |
| `list_leave_requests` | yes | — | yes | — |
| `approve_leave_request` *(writes)* | yes | — | yes | — |
| `get_audit_log` | yes | — | — | — |

Three things are enforced separately, because they are different questions:

- **Which tools exist.** A tool a role may not call is not listed to it at all, and calling it
  anyway is refused with a message naming the permission it needs.
- **Which columns come back.** A sales rep gets the same products as everyone else, with
  `costPrice` null and `masked` true. Nothing is silently zeroed — the field says it was withheld.
- **Which rows come back.** A sales rep's queries are narrowed to their own orders; a warehouse
  manager's to their warehouses. Asking for a warehouse outside your scope gives the same answer
  as asking for one that does not exist, so the two cannot be told apart.

## Quick start

```bash
dotnet run --project src/ErpMcp.Server
```

The first run creates `erp.db`, seeds it with fake data and prints four demo API keys **once**.
Copy them; only hashes are stored.

```bash
npm install --prefix dashboard && npm run dev --prefix dashboard
```

The console is then on <http://localhost:5173> and asks for the admin key.

```bash
npx -y @modelcontextprotocol/inspector@2.21.0 --cli http://localhost:5280 \
  --transport http --header "X-Api-Key: erpk_your_admin_key" --method tools/list
```

Or bring up the server and console together:

```bash
docker compose up
```

`docs/connecting.md` has the configuration for Claude Desktop, Claude Code and MCP Inspector over
both transports.

## Configuration

```jsonc
{
  "Erp": {
    "Database": {
      // "Sqlite" or "SqlServer"
      "Provider": "Sqlite",
      "ConnectionString": "Data Source=erp.db",
      "MigrateOnStartup": true,
      "SeedOnStartup": true
    },
    "Authentication": {
      "ApiKeyHeader": "X-Api-Key",
      "EnableJwtBearer": false,
      "JwtAuthority": "",
      "JwtAudience": "",
      // Over stdio there is no request to carry a key, so the caller is fixed per process.
      "StdioUsername": ""
    },
    "RateLimit": { "Enabled": true, "PermitsPerWindow": 60, "WindowSeconds": 60 },
    "AdminApi": {
      "Enabled": true,
      "AllowedOrigins": ["http://localhost:5173"]
    }
  }
}
```

Every value can be set as an environment variable instead, which is what the container does:
`Erp__Database__Provider=SqlServer`.

## Adapting this to a real ERP

The shape is meant to survive the swap. `ErpMcp.Domain` holds the entities and the policy
contracts; `ErpMcp.Data` holds the EF Core context; the tools in `ErpMcp.Server/Tools` are the only
code that knows how a question becomes a query. To point this at a real system, replace the data
project and leave the rest.

- **Microsoft Dynamics 365 Business Central.** Its OData and API endpoints already model items,
  sales orders and employees. Replace the `DbContext` with a typed client over those endpoints and
  keep the tool signatures; the policy layer never touches EF directly.
- **SAP Business One.** The Service Layer covers the same ground. Its session handling is the
  awkward part, so hold the session in a scoped service and let the tools stay unaware of it.
- **A custom SQL database.** Point the connection string at it and rewrite the entities. If the
  schema is wider than this one, add tools rather than adding parameters: a tool that answers one
  question well is easier for a model to use correctly than one that answers nine.

Whatever the source, keep the three checks above separate. Most access-control bugs in this kind
of system come from answering "may you call this?" and assuming it also answered "which rows?".

## Security notes

- **The database user can be read-only for most of this.** Nine of the thirteen tools only read.
  If you want the write tools disabled entirely, take `AdjustStock`, `CreatePurchaseOrder` and
  `ApproveLeaveRequest` out of the role map and they stop being listed, called or possible.
- **Writes are previewed, and the preview is enforced by a transaction, not by convention.** A
  write tool runs inside a transaction that is rolled back unless the call carried `confirm=true`.
  A tool that forgot to check the flag still cannot persist anything, and the preview's numbers are
  real because the work genuinely ran before being undone.
- **Keys are never stored.** Only a PBKDF2 hash (210,000 iterations, per-key salt) and a 12
  character prefix used to find the row. The demo keys are printed once, on first seed.
- **The audit log records the arguments with secrets removed.** Names are kept, values that look
  like credentials are replaced with `***`. You can see that a key was passed without the key being
  in the log.
- **Errors never leak internals.** A tool raises a message meant for the caller, or the client gets
  a generic failure. Stack traces do not reach the model or the audit log.
- **An invalid key is refused vaguely on purpose** — "The API key is not valid." — so a probe
  cannot learn whether a key exists.
- **Reading the audit log is itself privileged.** `/api/admin` requires an admin key; a valid
  non-admin key gets 403 rather than a filtered view.

## Running the tests

```bash
dotnet test
```

```bash
npm test --prefix dashboard
```

The server suite boots the real server over HTTP and over stdio and talks to it as a client would,
rather than calling the handlers directly, so the transports, the filters and the audit log are
covered as they actually run.

## Layout

| Path | What is in it |
|---|---|
| `src/ErpMcp.Domain` | Entities, enums, policy contracts, API key hashing |
| `src/ErpMcp.Data` | EF Core context and the seed data |
| `src/ErpMcp.Security` | The policy, API key authentication, claims |
| `src/ErpMcp.Migrations.*` | One migrations assembly per provider |
| `src/ErpMcp.Server` | Tools, resources, filters, admin API, both transports |
| `dashboard` | The admin console |
| `tests/ErpMcp.Tests` | 251 tests |
| `docs/connecting.md` | Client configuration |
| `docs/designing-one-of-these.md` | The method this was built with, for any system |
| `DEMO.md` | A 90-second walkthrough |
