# Guide: writing with Atelier

*[Deutsch](12-user-guide_de.md) · **English***

*Last updated: 2026-11-28 (review rounds with advisors and the final style edit, D-093; before that 2026-11-27: “Extra careful” removed, one way of writing, long texts too, second addendum to D-087; D-091: stage 8d, older requests; before that Tell Atelier once with its promise, addendum to D-083; looking things up on the web switched on for everyone, addendum to D-074)*

This guide is for everyone who uses Atelier in the web browser. You need no technical knowledge. The page **How it works**
(`/how-it-works`, also open without signing in) shows the same in short, with the features that are switched on for you right
now.

## What Atelier does

You say what you need written. Atelier plans it, writes it, has several separate checks read it, improves it where they find
something worth changing, checks it again, edits the wording at the end and tells you what is still open. You decide what to send.

```mermaid
flowchart LR
    A["You ask<br/>(a sentence, files if you have them)"] --> B{"Something important<br/>missing?"}
    B -- "yes" --> C["Up to 3 short questions<br/>with answers to click<br/>(you can skip)"]
    B -- "no" --> P
    C --> P["A plan: what your text has to meet"]
    P --> D["The writer drafts the text<br/>gaps stay in [brackets]"]
    D --> E["Several separate checks"]
    E -- "something worth changing" --> D2["Improve, then check again<br/>(a new draft replaces the best one only when the checks judge it better)"] --> E
    E -- "done, or the limit is reached" --> S["Final style edit<br/>compared with the checked text"]
    S --> F["Your text<br/>+ what was checked<br/>+ open points<br/>+ assumptions"]
    F --> G["Download<br/>Word · PDF · Markdown"]
```

The questions step and some other features can be switched off by the administrator. The page How it works always shows what
is on for you.

## Step by step

### 1. Ask

Open **New**. Write in your own words what you need, for example: "Write a short, friendly email to a customer about a two-week
delivery delay." You do not need special phrasing.

**Files** (optional): add PDF, Word (.docx), text or Markdown files by dropping, pasting or choosing them. After each file you see
a short receipt: what Atelier read, with pages, characters and how well it could be read.

- Up to 10 files per request, each up to 25 MB (default settings).
- Up to 150,000 characters in all, the writer gets the files completely. Up to 600,000 characters it gets a table of contents and
  searches the parts that matter. Above that you choose the pages of a PDF to use; Start stays locked until it fits.
- Scanned pages (photos of paper) cannot be read.
- You cannot add files to a request later. Add everything before you press Start.

### 2. Answer a few questions (or skip them)

If something important is missing, Atelier asks up to three short questions before it starts, each with answers to click. You can
also write your own answer where it is offered, press **You decide**, or press **Just start**. What Atelier still has to guess is
written down as an assumption, and you can correct the assumptions it shows you. If you skip one of these questions (or press **You
decide**), the writer is told not to say yes or no for you on it, and the result lists the question under "Open points". This does
not cover things Atelier did not ask about or its assumptions; if you start while Atelier is still reading your request, the writer
only gets a general reminder of the same rule. Check the text before you send it.

Atelier asks only before it starts, never while it writes. If nothing important is missing, it starts at once.

### 3. Wait

A short text usually takes 2 to 10 minutes. A long text with files can take up to about an hour. You can leave the page; your
text waits under **My work**. The page shows the step it is at. You can stop a request with **Stop**.

### 4. Read the result

The page of your request shows, from top to bottom:

| Part | What it means |
|---|---|
| **Your text** | The finished text. Gaps the writer could not fill stand in [square brackets]. |
| **What was checked** | Only the checks that really ran (see below): the plan, every round with every check and whether it could be completed, what was changed, which draft you got and what became of the final style edit. Always ends with: "These checks look for the problems named here. They do not prove that everything in the text is right." |
| **Open points** | "Fill these in before you send the text" (the gaps), checks that were not met, passages that may not be backed by what you gave, problems found in your files. |
| **Assumptions** | What you did not say and what was assumed. |
| **Looked up** | Only when Atelier looked something up on the web for this request: the search words that were sent (only you see them), and passages copied word for word from the pages, with the page and the day. They show what the pages say, not that it is true. If nothing could be looked up, one sentence says why (for example, the daily limit was reached). |
| **From your files** | Which files were used and how. |
| **How it was made** | Your request, the steps and the versions. |

The state at the top says **Ready** or **Ready – please check** (there are open points you should look at).

### 5. Download or change

Download the text as **Word, PDF or Markdown**. The file holds only the text; the open points stay on the page.

**Change something** (when it is switched on for you): below a finished text, say in your own words what to change. Atelier writes
a new version and keeps the earlier ones; **Show changes** shows the difference. The writer is asked to make only that change, and
the new version goes through the same checks. The final style edit at the end can also reword other passages; the result says how
many. Nothing guarantees that nothing else changed, so read the new version. If it is noticeably longer than the one before, a note
above the text asks you to check the new parts. While this feature is off, the button does not appear.

**If only the final style edit is missing** (for example because its service did not answer), the order page offers to make just
that step. It starts a new version from the text you have; it is not offered once a later version has a text.

## What the checks mean

| Line in "What was checked" | What happened |
|---|---|
| The text was checked by … independent checks … | Several checks read the delivered draft: automatic checks without AI, an AI that compares the facts with what you gave, one that compares the text with your request and its purpose, and one that reads it as the person it is for. If it was revised, the line says how often, and whether it was checked again. |
| … of … points were met by the checked text | Before writing, Atelier planned what the text has to meet. The points you asked for in your own words are marked as such. |
| Draft … of … was delivered | Of all drafts written during the checks, you get the one the checks judged best. A draft is a text written inside one request; a version is what you get from a request or a change. |
| Last, the wording was edited to remove stock phrases … | The final style edit took out filler and typical AI phrases. It was compared with the checked text; the line says how many words there were before and after. If it was used only in part, changed nothing or was not used, the line says so and why. |
| Checked automatically: the text … | Checked without AI. A few basics always: the text is not empty and starts with the text itself, not with a remark to the reader. Length, language, gaps, lists or headings and words to use or avoid only when your request asked for them. |
| Facts in the text were compared with … | Another AI compared the facts in the text with your request, your answers and your files and lists passages it could not find there. Passages it is sure about go to the writer once, who checks them against what you gave and removes them or leaves a gap if they are not there; the other passages are suggestions that may be left as they are. It can miss things, and it often points at harmless sentences too, such as a closing line or a signature. With very long files it compares the text only with your request and answers, and the line says so. |
| Totals in your files … | Sums in your files were added up again without AI. If one does not match, you see both figures. |
| Changed after the check | What was changed because of a check. |

## About me

Under **About me** (your menu at the top right) you can save your name, what you do, your organisation, how readers are addressed,
your language, how you sign off, what never to do and other notes. Atelier uses it in every text, so you do not have to repeat it.
Only you can change it.

**Tell Atelier once.** When a text had to guess or leave open your name, how you sign off, how readers are addressed or your
language, and About me has nothing on it yet, the result shows a field for it with **Save**. What you save there goes into About me;
if that field was filled under About me in the meantime, nothing is overwritten and the result says “Already saved under About me”.
From your next request on, Atelier takes it from About me instead of guessing or asking, and the writer gets it with every new
request (hence the heading “Tell Atelier once – your next requests get it from About me”). The text you are looking at keeps the details it was written with, and so does every change you ask for to it with
“Change something” – also a detail you have deleted under About me since then. To have the new value in this text, write it into
your change. The result also says what the writer got from About me with that request (“With this request the writer got from
About me: …”). You change or delete it under About me; that counts for your next requests. Whether the writer really uses it, for
example your sign-off word for word, depends on the text: check the result as always.

## Where your words go

- Your request, your answers, your About me details and your files go to the AI services this Atelier uses to plan, write and check
  the text.
- The final style edit sends the finished text to OpenRouter, a service that passes requests on to operators of AI models, and from
  there to an operator of the model Kimi K3.1 Pro. With it go the kind of text and a few rules taken from your request, such as a
  length or words that must appear. Your request, answers, About me details and files are not sent in this step; whatever of them is
  in the finished text goes with the text. Atelier asks for operators without data storage and without training on the data; this
  does not mean that nothing is kept anywhere. The privacy page of your Atelier says more.
- Atelier may look things up on the web, but only when you add no files. Then a web search service
  gets a few short search words taken from your request. Atelier tries to leave out email addresses, phone numbers, account numbers and street addresses that it recognizes. It does
  not recognize every form, and names or other personal details in your request can end up in the search words. Your answers and
  files are never sent. Words from your About me details are held back unless you also wrote them in your request, but a
  translated or reworded detail can slip through. The result shows which search words were sent. A change of a finished
  text uses what was looked up the first time and does not search again. There is a daily limit; once it is reached, the text is
  written without looking things up, and the result says so.
- Only you and the administrators of this Atelier can see your requests.
- Atelier keeps your request, your text and what it read from your files until you delete the request under My work. Deleting it
  also deletes the files that no other request uses. The original file is removed about 30 days after the last request that used it
  finished; the text read from it stays with the request.

## Earlier versions of Atelier

Earlier versions had other ways of working and a box **Extra careful**. They are gone: Atelier writes every text, long ones too, in
the same way. Since version 2.1 that way has a plan, several checks, revisions and the final style edit
([what changed in version 2.1](17-version-2-1.md)); version 2.0 had one check and at most one correction. An administrator can
switch back to that simpler way; the page How it works says which way is on. Requests from before the database was cleaned up
are no longer there. The version with configurable crews is
[version 1](https://github.com/chr0mcom/geef-atelier/tree/v1.0.0).

## What Atelier does around the writing

- The writer gets your whole file (up to the limit above); nothing is shortened first. If it seems to have read only parts, the
  result says so.
- It asks before it starts, and it is built to ask only what changes the result.
- It is built to show what it did not know: the writer is asked to leave gaps, and guesses are listed.
- It says what was checked and what was not, and never claims the text is right. A check that could not be completed is named.
- It knows your About me details.
- Every request, version and download stays under My work.

What it does **not** do: it can still be wrong; it is not a chat; it does not learn from your earlier texts (only About me carries
over); it cannot read scans (photos of paper).

## When something goes wrong

- **"No text – something went wrong"**: press **Try again** or **Start again with the same request**; your request and files are filled in again.
- **A file cannot be used**: the receipt says why. Try another version of the file (for example a PDF with text instead of a scan).
- **Start stays grey**: the line next to it says what is missing (a request, a file still loading, too many characters).

More: the page How it works in the app (`/how-it-works`), the [guide for AI assistants](13-ai-assistant-guide.md) and the
[guide for administrators](14-admin-guide.md).
