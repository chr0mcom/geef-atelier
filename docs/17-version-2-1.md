# Version 2.1: what changed

*[Deutsch](17-version-2-1_de.md) · **English***

*Last updated: 2026-11-28*

**Version 2.1 brings back what Geef is about: a text gets better in review rounds.** Version 2.0 wrote a text once, checked it
once and corrected it at most once. Version 2.1 plans first, has several separate checks read every text, revises it where they
find something worth changing, checks it again and ends with an edit of the wording that takes out typical AI phrases. This is the
way every text takes, not an option to tick.

> **Looking for version 1, the version with configurable crews, for example from an article?**
> **→ [Browse version 1](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0)** (tag `v1.0.0`) ·
> [Release v1.0.0](https://github.com/chr0mcom/geef-atelier/releases/tag/v1.0.0) ·
> [what changed from version 1 to version 2](16-version-2.md)

Version 2.1 does not bring the crews of version 1 back. There is still one way of writing, the same for everyone, and nothing to
put together. The decision behind this page is
[D-093](05-decisions-log.md#d-093--review-rounds-with-advisors-and-a-final-style-edit-are-the-standard-way-2026-11-28).

## At a glance

| | Version 2.0 | Version 2.1 |
|---|---|---|
| Before writing | at most three questions | at most three questions, then a **plan**: what the text has to meet |
| Who writes | one writer | the same writer |
| Who checks | rules without AI and one fact check that only reported | four separate checks: rules without AI, the fact check, a check of your rules and the purpose, a critical first reader |
| Advisors | none | two: one plans before the first draft, one decides before each revision what to change |
| Repetition | at most one correction, as shipped only for a broken fixed rule | review rounds: revise, check again, keep the better draft; at most four drafts |
| Which draft you get | the first one, or its one correction | of up to four drafts, the one the checks judged best |
| Last step | none | a **final style edit** of the whole text, compared with the checked text |
| Services you need | Claude Code and OpenAI Codex | the same, and an OpenRouter key with credit for the final style edit |
| Time for a short text | minutes | usually 2 to 10 minutes |
| Changing a finished text | the same way as a new text in 2.0 | the same review rounds and the final style edit |

## How a text is made now

```mermaid
flowchart LR
    A["Request<br/>(+ files)"] --> B["At most 3<br/>questions"]
    B --> P["Planning advisor:<br/>what the text has to meet"]
    P --> W["Writer"]
    W --> C["Four separate checks"]
    C -- "something to change" --> E["Revision advisor:<br/>what to change, what to keep"]
    E --> W
    C -- "nothing open,<br/>or a limit is reached" --> S["Final style edit,<br/>compared with the checked text"]
    S --> R["Text, what was checked,<br/>open points, assumptions"]
```

### Who does what

The middle column gives the names as the pages of the application show them.

| Role | Name on the page | What it does |
|---|---|---|
| Planning advisor | Planning | Reads your request, your answers and your files before anything is written and writes down what the text has to meet: the points you asked for in so many words, points that follow from the kind of text, the reader, the purpose, risks and advice. |
| Writer | Writer | Writes the first draft with this plan and later the revisions. It is the same writer as in version 2.0. |
| Check without AI | Automatic checks | Fixed rules read from your request, such as length, language, gaps, headings, words to use or avoid. |
| Fact check | Fact check | An AI model compares the facts in the text with your request, your answers and your files and lists passages it cannot find there. |
| Check of the request | Your rules and the purpose | An AI model checks whether the text does what you asked and serves its purpose. With longer texts it also checks whether the material is covered. |
| First reader | A critical first reader | An AI model reads the text as the person it is for and says what stands in the way. |
| Revision advisor | Revision plan | Turns the points of the checks into a plan for the writer: what to change, what to keep, which suggestions to leave out and why. |
| Style editor | Final style edit | Kimi K3.1 Pro over OpenRouter edits the wording of the checked text. |
| Guards of the style edit | Checks of the final edit, Comparison with the checked text | Rules in code and one AI model compare the edited text with the checked one. |

The models of all roles except the style editor come from the model matrix, as before; the two advisors use the stronger models.
A role whose model fails is usually tried once more with a model of another provider, never one that is paid per request.

Three rules keep the advisors and checks in their place:

- **The planning advisor cannot change what you asked for.** It may not suggest wording, and it may not change, weaken or
  reinterpret what you asked for. A point counts as "asked for in your own words" only when the code finds its quote in your request, your
  answers or your files. Points that only follow from the kind of text never stop a text on their own. A length given in minutes
  or pages is turned into a range of words by the code, and the result names that assumption.
- **No check has to find something.** A check that could not be completed is named as such and never counts as a finding. Every
  quote an AI model gives is searched in the text by the code; a note whose quote is not there is counted and never passed on.
- **The revision advisor cannot wave a blocking point away.** If it thinks such a point is wrong, the writer is told to check
  first and to leave the passage only if the point is already met.

If the planning advisor fails, the text is checked against the rules found in your request, and the result says so. No failure
of an advisor costs you the text.

### One round

1. The four checks read the draft at the same time.
2. If something is worth changing, the revision advisor writes the plan. Passages the fact check is sure are not backed go to
   the writer once, whatever the plan says: the writer keeps a passage that your request or your files support, and otherwise
   cuts it or leaves a gap in [brackets].
3. The writer revises. When a new draft made something worse that was fine before, the next step can be a targeted repair
   instead of a full revision.
4. The same checks read the new draft and say for every earlier point whether it is fixed, still there or new.
5. The acceptance rule decides whether the new draft replaces the best one so far.

A first draft with nothing worth changing goes straight to the final style edit. A revision only for suggestions happens once at
most, and only when the revision advisor plans a change; small suggestions alone start no revision.

### When a new draft is accepted

A revision is not better just because it is newer. The new draft replaces the best one only on evidence:

- A draft that lost a large part of the text although nobody asked for a shorter text is rejected.
- A draft that the fact check or the check of your rules could not read, while they did read the best one, cannot be judged and
  does not replace it.
- If a check without AI passed before and fails now, or a point you asked for was met and is now broken, the draft is not used
  as it is and gets a targeted repair.
- Everything else is weighed as a whole. Every draft gets a score over all its findings: 3 for each failed check without AI and
  each broken point you asked for, 2 for every other open point that has to be fixed, 1 for each passage the fact check flagged.
  The lower score wins, unless the new draft has more than two flagged passages more than the best one. A draft with a higher
  score gets a targeted repair if it fixed something, and is rejected otherwise. With equal scores the new draft wins only if at
  least one earlier point is confirmed as fixed, nothing serious is new in the changed passages and the fact check flags no more
  passages than before.

You always get the draft that is best by these rules, not the last one. The weights are a decision, not a measured value.

### When the rounds end

The rounds end when nothing that has to be fixed is open, after four written drafts, after two rejected drafts in a row, when a
revision could not be written, when the checks do not answer for a new draft, or when a limit on model calls, input or time is
reached. A text whose points are not all settled is delivered anyway, with those points listed as open. A text counts as settled
only if nothing that has to be fixed or could not be judged is open on the delivered draft and at least two of the three checks
by AI models answered, among them the check of your rules.

## The final style edit

After the rounds, the **whole** text goes through one edit of its wording, also when you only changed a sentence of an earlier
version. The model is Kimi K3.1 Pro (`moonshotai/kimi-k3.1-pro`) over OpenRouter. It removes filler, stock phrases and the
patterns that make a text sound machine-written. No other model ever stands in for it.

The prompt for this step was written by the operator of the project and is used word for word. It is part of this repository:
[`src/Geef.Atelier.Infrastructure/Pipeline/Review/Style/lektorat.de.md`](../src/Geef.Atelier.Infrastructure/Pipeline/Review/Style/lektorat.de.md)
(in German; a test checks that the file is unchanged). The code only fills in the kind of text, a few fixed rules and the text
itself.

### Safeguards

An edit of the wording must not change what the text says. Three things watch over that:

- **Rules in code**, section by section, compare the checked text with the edited one: numbers by their value, names of months
  and weekdays, links, e-mail addresses, placeholders in [brackets], code, quoted passages, words that must appear, passages
  that must stay word for word, the language, headings when the structure was asked for, growth and heavy cuts. On the whole
  text, no check without AI that passed before may fail afterwards.
- **A comparison by an AI model** looks for statements that were changed, added or lost and for points you asked for that the
  edit broke. Its notes count only when the code finds their quotes. A lost number, name, date, step, condition, limit, promise,
  request, example, definition or position is always a violation. Of other dropped statements at most two are tolerated, and the
  result then lists what is no longer in the text.
- **Fallbacks.** A section with a violation goes back to the checked wording. A violation on the whole text, or more than half
  of the words in sections that went back, leads to exactly one second try that names what went wrong. If that still fails for the
  whole text, the edit is not used at all.

Whatever happens, you get a text. The result says what became of the edit, and why:

| On the page | Meaning |
|---|---|
| Used | The edited wording is your text. The line shows the words before and after. |
| Used in part | Some sections kept the checked wording because the edit changed something there. |
| No change | The edit returned the text as it was. |
| Not used, or Not done | You got the checked text. "Not done" means the edit was never tried, "Not used" that it was tried and its result was not taken. The reason is given: switched off, not set up, no credit, no usable answer, no time left, it changed what the text says, or it could not be compared. |

### Without an OpenRouter key or without credit

The final style edit needs an OpenRouter account with credit. Without it, nothing else stops working:

- **No key:** the application starts and logs a warning. Every text is planned, written and checked as described and delivered
  without the final style edit, and every result says that this step is not set up on this server.
- **No credit:** OpenRouter answers that the account has no credit. Atelier does not try again, delivers the checked text, says
  in the result that the service has no credit left, and marks the text with the warning `style.no_credit`. The watch script
  `scripts/atelier-watch.sh` reports the first such text.
- **Catching up:** a text that only misses this step can get it later. Only the person who ordered the text can start that, on
  the page of the request, and only while the step can work on this server. It creates a new version from the text you have.

### What goes to OpenRouter

The finished text, the kind of text, a few fixed rules (such as a length, words that must appear, passages that must stay) and,
on a second try, short lines about what went wrong. Your request, your answers, your About me details and your files are **not**
sent in this step; whatever of them is in the finished text goes with the text. Every request asks OpenRouter for operators
without data storage and without training on the data, and names the operators that are allowed. That request alone does not
rule out every kind of storage: whoever hosts Atelier should also turn on "ZDR only" for this model in the OpenRouter account
([admin guide](14-admin-guide.md#the-final-style-edit-openrouter)). The privacy page of the application names OpenRouter and what
is sent.

## What it costs: time and model calls

Version 2.1 is slower and uses more model calls than version 2.0. That is the price of the rounds.

- **Model calls.** A text that needs no revision takes seven calls: planning, writing, three checks by AI models, the style
  edit and its comparison. Every revision adds five: the revision plan, the rewriting and the three checks. A second try of a
  role, or a long text that is edited in several pieces, adds more. The limit is 28 calls per text, four of them kept for the
  final style edit. The questions before the start and looking things up on the web come on top, as in version 2.0.
- **Time.** A short text usually takes 2 to 10 minutes. A long text with files can take up to about an hour; the limit for one
  text is 55 minutes, and a revision is only started when it still fits before the time kept for the final style edit. A fourth
  draft therefore happens only when the earlier ones were quick.
- **Money.** The writer, the advisors and the checks use the accounts for Claude Code and OpenAI Codex that are signed in to the
  gateway, as in version 2.0. Of the new parts, only the final style edit is billed per request, by OpenRouter.

## What is proven and what is not

Be careful with the word "better". This is what the project can say today:

- A **small blind comparison** on invented tasks was **mixed**. The review rounds helped where the first draft broke a length
  requirement or added statements that nothing backed. In one persuasive text, a job application, the checked version was judged
  worse than the first draft. Simple tasks showed no clear difference.
- This **does not show a general improvement**.
- The **planned acceptance measurement**, with a rule fixed in advance, **is still open**. If the rule is missed, the rounds will
  be improved, not removed.
- The error rates used when the acceptance rule was tested in a simulation are assumptions, not measurements.

What is covered by tests: the rules as plain code (quotes, the plan, findings, acceptance, when the rounds end, the time budget,
the guards of the style edit against stored outputs for invented texts), the whole way through the real wiring for accepted,
repaired and rejected drafts and for every failure of a role, and what a person sees in the browser. Tests show that the rules
do what they say. They do not show that texts get better.

Known limits:

- "Fixed" rests on the judgement of the check that raised the point. A point of the fact check counts as settled when the
  flagged passage is no longer in the text, which does not prove that the new wording is right.
- The text can still be wrong. The fact check can miss things and also flags harmless sentences.
- Very long texts that are edited in several pieces are less tested than short ones.

## What you see

In the browser, **What was checked** now shows the plan, every round with every check and whether it could be completed, what
the writer was asked to change, which draft you received, points that stayed open or were not followed, and the final style
edit with the words before and after. Over MCP, `get_order_result` returns the same as `review`
([guide for AI assistants](13-ai-assistant-guide.md)). The guide for users explains every line:
[what the checks mean](12-user-guide.md#what-the-checks-mean).

## Upgrading from 2.0.0

**The upgrade is in place. Nothing is reset.** Unlike the step from version 1 to version 2, the database stays.

1. Take a database backup ([README](../README.md#backup--restore)).
2. Set the OpenRouter key in `.env`: `LLM_OPENROUTER_API_KEY=<your key>`. The variable already existed in 2.0.0 as an optional
   one; from 2.1 on the final style edit needs it. In the OpenRouter account, add credit and turn on "ZDR only" for this model
   ([admin guide](14-admin-guide.md#the-final-style-edit-openrouter)).
3. Update as usual ([README](../README.md#restart--update)): get the code, build both images, start the gateway, then the web
   app.
4. At its start the web app applies one new database migration by itself. It only adds five empty columns to two tables;
   nothing is deleted or rewritten, and your requests, texts and accounts stay as they are.
5. Place a short request and look at **What was checked**: it should show the plan, the checks and the final style edit as
   "Used".

No other setting is required. `docker-compose.yml` has no new variable, and the MCP tools keep their names; `get_order_result`
gains the field `review`.

## Switches and the way back

Both new parts are switched on as shipped. They are settings of the web service, read at start
([how to set a switch](14-admin-guide.md#switching-features)):

| Setting | Shipped | What `Off` does |
|---|---|---|
| `Review:Mode` | `On` | New requests take the way of version 2.0: one writing call, the checks without advisors, at most one correction, no final style edit. |
| `Review:ModeOverrides:<user>` | empty | The same for one person. |
| `StylePass:Mode` | `On` | The review rounds stay; the final style edit is left out, and every result says so. |

The limits (`Review:MaxVersions` 4, `Review:MaxModelCalls` 28, `Review:RunTimeLimit` 55 minutes and the others under `Review:*`
and `StylePass:*`) can be changed; a value that cannot work stops the start with a message.

The way back, in this order. Before each step check the current state: no request is waiting or being written, and the gateway
is healthy.

1. `StylePass__Mode=Off`: without the final style edit.
2. `Review__Mode=Off`: without review rounds, as in version 2.0.
3. The image of version 2.0.0. The database keeps its additional columns; the older image runs on it and shows texts written
   with 2.1 with their text and the basic report.

## Read on

| You want to … | Go here |
|---|---|
| use it in the browser | [guide for users](12-user-guide.md) |
| use it from an AI assistant | [guide for AI assistants](13-ai-assistant-guide.md) |
| set the switches, the OpenRouter key and "ZDR only" | [guide for administrators](14-admin-guide.md) |
| see where the parts are in the code | [guide for developers and hosts](15-developer-guide.md), [architecture](02-architecture.md) |
| read every rule with its reasons | [D-093 in the decisions log](05-decisions-log.md#d-093--review-rounds-with-advisors-and-a-final-style-edit-are-the-standard-way-2026-11-28) |
| know what version 2.0 changed | [version 2: what changed](16-version-2.md) |
| find version 1 | [tag `v1.0.0`](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0) |
