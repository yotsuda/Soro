# A customer's logs, from the zip to the answer

For someone in technical support: a customer sends a zip of logs, and an answer is due. This goes through one
case from the first command to the page that is sent back. Everything below was run as written, on the
`soro` command line; the same book opens in VS Code (its preview shows the tables, the marks and the page), and
an AI can write it for you ([With an AI](../README.md#with-an-ai)).

(日本語: [SUPPORT_LOGS.ja.md](SUPPORT_LOGS.ja.md))

The case: `case-12345.zip` holds the logs of an agent (three files, written in turn), the log of a service
(another format, in UTC) and the machine's event log exported as CSV (Shift_JIS). The customer says the agent
"stopped for a while in the afternoon".

## 0. Installing

Install the extension: [Soro CSV and Log Spreadsheet](https://marketplace.visualstudio.com/items?itemName=yotsuda.soro)
(`code --install-extension yotsuda.soro`). Nothing else is needed. The `soro` command comes with it: open a
terminal in VS Code (*Terminal: New Terminal*) and the commands below work as written. Without VS Code, take the
archive of your platform from the [Releases](https://github.com/yotsuda/soro/releases) and put its folder on your
PATH.

In VS Code, the first step is also a right-click: on the zip in the explorer, *New Soro Book of What Is in Here*.

## 1. One command: what is in the zip, and a book that reads it

```
soro new case-12345.zip
```

Nothing is unpacked by hand. Soro looks at what the zip holds, writes `case-12345.soro` beside it, calculates
it, and shows an overview:

```
all: 7,722 rows from 2027-03-02 00:00:25.259 to 2027-03-02 18:03:47 (18h 3min), by time.

## How often each writes, and its silences
  source       rows   usual      silences  longest    last row
  agent        6,189  5s         1         37min 43s  2027-03-02 18:00:01.174
  service      1,505  22s        0         40s        2027-03-02 09:00:21.380
  application  28     19min 50s  0         37min 27s  to the end

The longest silences (1 of 1):
  agent: 37min 43s (usual 5s), from 2027-03-02 14:02:07.730 at Agent2.log:1536 to 2027-03-02 14:39:50.402 at Agent2.log:1537
```

The agent wrote nothing for 37 minutes, and the overview names the line before the silence. It also counts the
rows by level and by the shape of what they say (`Job 9 completed in 9 ms`: 845 rows), which is where an
unfamiliar log is first read.

The book it wrote is short, and is yours to change:

```
book "case-12345"
  mask secrets
  // some of these files hold what looks like a secret (a token, a password written out): hidden wherever the book is shown; the files are as they were

folder "case-12345.zip"

table application from "Application.csv"
  col 日時 : datetime

table agent from "logs/Agent*.log"
  format "[{time:datetime}] [{level:level}] {message}"

table service from "logs/Service.log"
  format "{time:datetime} {level:level} {message}"

table all from application, agent, service
  col source = source()
  col time
    of application = 日時
  col level
    of application = level(レベル)
  col message
    of application = メッセージ
  sort time
```

- **`mask secrets`** is there because the agent's log writes a token into an address. It is shown as
  `?token= ‹secret›` everywhere the book is shown: the preview, every answer to a question, every export, and
  whatever an AI is given. The files are not changed.
- A line a `format` does not read (a stack trace) stays with the row above it, and lines that begin like a row
  and are not read are counted and said, not dropped.

## 2. Say what the book cannot know

The overview ended with a warning: the service writes its times with `Z`, the others with no zone, so they do
not sort as the moments they were. The customer's machine is in Japan; say so, under `book`:

```
book "case-12345"
  zone +09:00
```

Now a line the service wrote at `05:02:05Z` stands at 14:02:05, among the agent's lines of that moment.

## 3. Keep what you found in the book

```
pair silences from all
  by source
  time time
  gap since to until over usual
  col length = until - since

mark outage = largest(silences where source = "agent", length)

check count(service where message has "timed out" during outage) > 0
```

A silence is a row: the row before it, the row after it, how long. `outage` names the agent's longest one by what
it is, not by a time typed in, so the same lines find it in the next customer's logs. The check says what you
concluded, and fails, with the rows, if it stops being true.

Questions are asked without changing the book:

```
soro query case-12345.soro "all show time, source, level, message around outage.since within 30s"
soro query case-12345.soro "all show count() by source, level"
```

## 4. The answer, with its numbers quoted from the logs

```
page answer
  # 調査結果

  {{ text(outage.since, "M月d日 HH:mm") }} から {{ outage.length }}、エージェントがログを書いていない時間がありました。
  その間に、管理サーバーへの接続がタイムアウトしています（{{ count(service where message has "timed out" during outage) }} 回）。

  {{ all show time, source, level, message around outage.since within 30s }}
```

What stands in `{{ }}` is worked out from the logs: "3月2日 14:02 から 37min 43s … （31 回）". Nothing is copied
by hand, so nothing is copied wrong.

```
soro export case-12345.soro answer.md --tab answer
soro export case-12345.soro answer.pdf --tab answer --evidence --sources
soro export case-12345.soro case.xlsx
```

- Markdown to paste into the reply; a PDF, one HTML file or a Word document to attach.
- `--evidence` puts the rows the page rests on after it, as their files have them, with the lines around them
  (`Agent2.log:1536`): what a developer asks for first. `--sources` gives each number a footnote of what it was
  worked out from.
- The Excel workbook calculates the same by itself, with formulas, for a reader without Soro. Of a book that hides something (as this one does: `mask secrets` found a token), it holds the values as they are shown, and no formula: a formula over a masked cell would calculate on the mask. A table written as CSV is masked too.

## 5. The next case

The book is the way these logs are read. For the next customer, copy it and change one line
(`folder "case-12399.zip"`); or keep how the product's logs are read in one book, which names the folder it
reads without saying where it is,

```
table agent from logs "logs/Agent*.log"
  format "[{time:datetime}] [{level:level}] {message}"
```

and take it in from each case, which says where (by itself the common book has no folder to read, and says so):

```
use "../common/product-logs.soro"
folder logs "case-12399.zip"
```

A customer rarely sends every kind of log the product writes. In the common book, a table whose files may not
be there says so by a `?` after its name, and is a table of no rows in a case that has none of them (its columns
are those its `format` names, and each `col NAME : TYPE` written under it); without the `?`, a table that finds
no file is an error, so that a pattern mistyped is not taken for a log that was not sent:

```
table agent? from logs "logs/Agent*.log"
  format "[{time:datetime}] [{level:level}] {message}"
```

A claim a page makes of a log that was not sent (`{{ check … }}` of a table of no file) is shown with `–`, not ✓,
and is a warning (SR284): it holds of no rows, and the logs bore nothing out. Take the sentence out of that case's
answer, or say that the log was not there.

When a new version of the product writes a line the format does not read, Soro says how many lines it could
not read and shows the first: the book is put right once, for everyone.

## Before a customer's logs go to an AI

Soro itself sends nothing anywhere. Used with an AI, what its tools answer (a few rows, counts, findings)
becomes part of the conversation and reaches the AI's provider. Whether that is allowed for a customer's data
is for your contract and your company's rules to say; Soro gives you what to decide with:

- `mask secrets`, and `mask COLUMN` for a column that must not be shown at all.
- `SORO_MCP_RECORD`: a record of every answer the AI was given, word for word.
- The whole of this without an AI: the commands above, and the same book in VS Code.

What Soro reads, writes and runs, for a security review: [SECURITY-REVIEW.md](SECURITY-REVIEW.md).

And check before you answer: a number in the reply is a click away from its line in the customer's file (`at`
in a query, `--evidence` in an export). Open it.
