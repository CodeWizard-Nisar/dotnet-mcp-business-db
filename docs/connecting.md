# Connecting a client to ErpMcp

The server speaks MCP over two transports, and every client below works with either:

| Transport | When to use it | Who the caller is |
|---|---|---|
| **Streamable HTTP** | the server runs as a service, several users, Docker | the user whose API key the request carries |
| **stdio** (`--stdio`) | a desktop client launches the server itself | one fixed user, set in the config |

All four demo users exist in both. What differs is only *how* the caller is identified.

## Getting an API key

Keys are generated on the first run and printed once, because only their PBKDF2 hashes are
stored. They cannot be recovered afterwards — delete the database to get a new set.

```bash
dotnet run --project src/ErpMcp.Server
```

```bash
docker compose logs erp-mcp | grep erpk_
```

Either prints a block like this:

```
 admin        Admin              erpk_...
 wh.manager   WarehouseManager   erpk_...
 hr.manager   HrManager          erpk_...
 sales.rep    SalesRep           erpk_...
```

Pick the user whose access you want to demonstrate: the tools a client is shown, the rows it
gets back and whether cost price and salary are visible all follow from that choice.

## MCP Inspector

The quickest way to see the tool list and call a tool by hand. Over HTTP:

```bash
npx @modelcontextprotocol/inspector --cli http://localhost:5280/ --transport http --header "X-Api-Key: erpk_your_key_here" --method tools/list
```

Calling a tool, with each argument passed separately:

```bash
npx @modelcontextprotocol/inspector --cli http://localhost:5280/ --transport http --header "X-Api-Key: erpk_your_key_here" --method tools/call --tool-name get_stock_levels --tool-arg lowStockOnly=true --tool-arg limit=5
```

The same server over stdio, where the Inspector launches the process itself:

```bash
npx @modelcontextprotocol/inspector --cli dotnet run --project src/ErpMcp.Server --no-launch-profile -- --stdio --method tools/list
```

Drop `--cli` for the browser UI instead of terminal output.

> The Inspector gives a spawned server a clean environment rather than passing yours through, so
> `Erp__Authentication__StdioUsername` has to be set in the config that launches it — as the
> client configs below do — not exported in your shell.

## Claude Desktop

Edit the config file, then restart Claude Desktop:

- macOS: `~/Library/Application Support/Claude/claude_desktop_config.json`
- Windows: `%APPDATA%\Claude\claude_desktop_config.json`

### Over stdio

One entry per demo user — which is how you show two roles side by side in the same client:

```json
{
  "mcpServers": {
    "erp-sales-rep": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "/absolute/path/to/dotnet-mcp-business-db/src/ErpMcp.Server",
        "--no-launch-profile",
        "--",
        "--stdio"
      ],
      "env": {
        "Erp__Authentication__StdioUsername": "sales.rep",
        "Erp__Database__ConnectionString": "Data Source=/absolute/path/to/erp.db"
      }
    },
    "erp-hr-manager": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "/absolute/path/to/dotnet-mcp-business-db/src/ErpMcp.Server",
        "--no-launch-profile",
        "--",
        "--stdio"
      ],
      "env": {
        "Erp__Authentication__StdioUsername": "hr.manager",
        "Erp__Database__ConnectionString": "Data Source=/absolute/path/to/erp.db"
      }
    }
  }
}
```

Both entries must point at the **same** database file, or each will create and seed its own.

For a published build, use the executable directly instead of `dotnet run` — it starts faster and
does not need the SDK:

```json
{
  "mcpServers": {
    "erp-admin": {
      "command": "/absolute/path/to/publish/ErpMcp.Server",
      "args": ["--stdio"],
      "env": { "Erp__Authentication__StdioUsername": "admin" }
    }
  }
}
```

### Over HTTP

With the server already running (`dotnet run` or `docker compose up`):

```json
{
  "mcpServers": {
    "erp": {
      "type": "http",
      "url": "http://localhost:5280/",
      "headers": { "X-Api-Key": "erpk_your_key_here" }
    }
  }
}
```

## Claude Code

Over HTTP, with the key as a header:

```bash
claude mcp add --transport http erp http://localhost:5280/ --header "X-Api-Key: erpk_your_key_here"
```

Over stdio, with the user in the environment. Everything after `--` is the command to launch:

```bash
claude mcp add erp-sales -e Erp__Authentication__StdioUsername=sales.rep -- dotnet run --project /absolute/path/to/dotnet-mcp-business-db/src/ErpMcp.Server --no-launch-profile -- --stdio
```

Check what is registered and that it connects:

```bash
claude mcp list
```

Remove it again:

```bash
claude mcp remove erp
```

Add `--scope project` to share the entry through the repository rather than keeping it to your
machine — but never with a real key in it, since that file is committed.

## What to try first

Ask the client to read `erp://whoami` before anything else. It returns the caller's roles,
permissions, warehouse scope and whether cost price and salary are visible, which tells the model
what it can do instead of letting it find out by being refused.

Good first questions, as the demo users:

| As | Ask | What it shows |
|---|---|---|
| `sales.rep` | "Which products are low in stock in warehouse 2?" | warehouse data without cost price |
| `sales.rep` | "What is the cost price of product 42?" | the field comes back masked |
| `hr.manager` | "Who has pending leave next week?" | HR data, salaries visible |
| `hr.manager` | "Approve that one" | the preview, then `confirm` |
| `admin` | "Show me the audit log" | every call above, including the denials |

## Troubleshooting

**The client shows no tools.** It is authenticated but holds no permissions, or the key is wrong.
Check `/health` first, then read `erp://whoami`: over HTTP a bad key gives 401 before any tool
list is reached.

**Over stdio the client reports the connection closed immediately.** Read the server's stderr: it
fails deliberately and says so when `Erp__Authentication__StdioUsername` is not set, because a
stdio process has no per-request place to carry a key and therefore has to be told who it acts as.

**Over stdio nothing works and the client logs a parse error.** Something has written to stdout,
which belongs to the protocol. Anything this server logs goes to stderr; a wrapper script that
echoes a line is the usual culprit.

**A tool the client could see yesterday is missing.** Tool visibility follows the caller's roles,
so a different key shows a different list. That is the access control working, not a fault.
