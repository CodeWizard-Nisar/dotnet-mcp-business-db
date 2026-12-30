# Designing one of these

A method for putting an AI assistant in front of a company's data without widening who can see
what. This repository is one worked example of it — an ERP — but nothing below is about ERPs.
The same shape fits a CRM, an HR system, a ticketing system, a logistics database, patient
records.

Read this before the first call with a client, and again before the first line of code.

---

## The principle

**The assistant is not a security boundary. The server is.**

A model can be argued with, confused, or prompted into cooperating. A server checking a role
cannot. So the model never receives data it then has to be trusted not to repeat — the server
decides what comes back, on every call, and sends only that.

Everything else here follows from that one sentence. If a design decision ever seems finely
balanced, ask which option would still hold if the model were actively trying to be unhelpful.

---

## Step 1 — Five questions that produce the spec

Ask these before discussing technology at all. The answers *are* the specification.

**1. Who is asking?**
Do people have individual accounts and roles today, or does everyone share one login? If there is
no per-person identity reaching the server, there are no permissions and no audit trail — only a
log saying somebody did something. Establishing identity is the first piece of work, and
sometimes the whole first phase.

**2. What is sensitive?**
Not "is this data sensitive" — *which fields*, and *to whom*. Salaries, cost prices, margins,
customer contact details, medical notes, anything that reveals a supplier relationship. Get a
list. This becomes the field-masking rules.

**3. Can anyone see only part of the data?**
Their branch, their region, their accounts, their own records. This is the question people forget
to ask and the one that leaks. It becomes the row-scoping rules, and it is enforced separately
from everything else.

**4. Does anything need to change, or is this read-only?**
Read-only halves the risk and most of the work. If writes are needed, name exactly which actions
— usually three or four, not everything. Each one needs a preview step.

**5. Does anything need to be provable?**
Audit, compliance, "show me who looked at what." Even where nobody asks, build it; it is cheap at
the start and near-impossible to retrofit honestly.

### The spec this produces

| | |
|---|---|
| **Roles** | |
| **Tools per role** | |
| **Fields hidden from whom** | |
| **Row limits per role** | |
| **Write actions (if any)** | |
| **Must be provable?** | |
| **Where the data lives** | |

Fill that table in on the call. Send it back the same day. If they correct it, you have just
avoided building the wrong thing.

---

## Step 2 — Four separate decisions

The common failure is treating these as one question. They are not, and they fail differently.

**Which tools exist for this person.**
Do not list a tool the caller may not use. The assistant cannot attempt what it never knew about,
which is a stronger guarantee than refusing afterwards. Keep the refusal as well, for anyone
calling the API directly.

**Which fields come back.**
Return the record with the field empty and a flag saying it was withheld. Do not silently drop it
and do not return zero — both teach the assistant to state something false. "Withheld" is
information; a missing key is a guess waiting to happen.

**Which rows come back.**
Narrow the query itself, never the results after the fact. And make "outside your scope" give the
same answer as "does not exist", or the error messages become a map of the business.

**What happens on a write.**
Do the work, show the real before-and-after, change nothing, wait for an explicit confirmation.
Enforce the rollback centrally — in a transaction every write passes through — so a tool that
forgets to check the flag still cannot persist anything. Convention is not enforcement.

---

## Step 3 — Where to put the rules

In **one place**, that every entrance passes through.

Most of these systems grow a second entrance: an MCP endpoint for the assistant, and a REST API
for an admin screen or another service. The moment the rules exist twice, they start to differ,
and the copy that drifts is the one nobody is watching.

The practical test: when a role loses a permission, how many files change? If the answer is more
than one, the design is wrong.

A good consequence of getting this right: anything that reports on the rules — an admin screen, a
matrix, a document for an auditor — can be *generated* from the policy rather than maintained
beside it. Generated documentation cannot lie about what the system does.

---

## Step 4 — Build order

Each step leaves something demonstrable. Resist doing them in parallel.

1. **Data and identity.** The schema, realistic fake data, and users with roles. Nothing else
   works until a request can be resolved to a person.
2. **Read tools, with the field and row rules inside them.** These rules live where the query is
   built; retrofitting them later means rewriting every query.
3. **The cross-cutting layer.** Tool visibility, the permission check, the audit log. One place,
   covering every entrance.
4. **Writes.** Preview and confirm, enforced centrally. Rate limiting if the client is exposed.
5. **Packaging.** Containers, the second transport, connection instructions for the clients
   people actually use.
6. **The admin view.** What happened, and what could happen.

Steps 1–3 are a working product. Everything after is making it usable by someone who is not you.

---

## Step 5 — Before you call it done

- A user who should not see a tool: is it absent from their tool list, *and* refused if called
  directly?
- A masked field: is it present, empty, and flagged — rather than missing or zero?
- A row scope: does asking for something outside it give exactly the answer that asking for
  something non-existent gives?
- A write without confirmation: does the database genuinely still hold the old value?
- The audit log: are refusals in it, and are credentials stripped from the arguments?
- An invalid credential: is the rejection vague enough that probing teaches nothing?
- An internal error: does the caller get a message rather than a stack trace?

Every one of these is a question you can ask out loud in a meeting. That is the point — these are
not implementation details, they are the product.

---

## What to push back on

- *"Just give it access to the database."* Then the model's judgment is the access control.
- *"We'll tell it in the prompt what not to show."* A prompt is a suggestion. A permission check
  is a permission.
- *"One API key is fine for now."* Then the audit log records that somebody did something, which
  is worth nothing to the person who has to answer for it.
- *"Can it just write to the system directly?"* It can. The question is whether anyone will trust
  it a second time after the first wrong write nobody saw coming.

Pushing back on these is not being difficult. It is the part of the job the client cannot do
themselves, and it is why the work is worth what it costs.

---

## Scoping signals

| What they say | What it means |
|---|---|
| "Everyone uses the same login" | Identity work comes first; it is a phase, not a detail |
| "Just read-only for now" | Smaller, safer, faster — hold them to it |
| "We need it to update records too" | Preview and confirm, plus a slower approval conversation |
| "We're regulated" / "we get audited" | The audit log is the deliverable, not a side effect |
| "The data's in [old system]" | The integration is the risk; cost the unknown separately |
| "Can we try it on one team first" | Say yes. One team, one role, two tools is a real pilot |

---

## The sixty-second explanation

> The risk isn't the AI being wrong — it's the AI being too helpful. Someone asks a question and
> gets back data they were never meant to see. So I don't let the AI decide. The server checks who
> is asking on every call, and three things separately: which tools they can use at all, which
> fields come back, and which rows. Anything that changes data is previewed first and only applies
> when it's confirmed. And every call is logged, including the refusals — so you can prove the
> controls work rather than hoping they do.
