# Soro CSV Spreadsheet

A CSV file of any size, as a spreadsheet in VS Code — and a spreadsheet language an AI can write.

Soro (揃, "aligned": rows and columns that line up, numbers that add up) is in two layers.

## The grid: a CSV file as a spreadsheet

Open a `.csv` or `.tsv` file and it opens as a grid. (The text is still there: *Open With… →
Text Editor*.)

- **Any size.** The file is read where it lies, and only what you change is kept in memory: a
  file of several hundred megabytes opens in about a second and edits like a small one.
- **Editing as in a spreadsheet.** Type into a cell, paste a block copied from Excel, cut,
  delete. Undo, redo and save are VS Code's own; a save keeps the file's encoding, its separator
  and its line breaks.
- **Filter, sort, find and replace**, go to a line, put rows and columns in and take them out.
- **Encodings and separators are found from the file**: UTF-8, UTF-16, Shift_JIS, EUC-JP, GB18030,
  Big5, EUC-KR, Windows-1252; comma, tab, semicolon, bar.

## The book: types, formulas, pivots and checks beside the data

A book is a plain text file (`.soro`) beside the CSV files. It says what the columns are and what
is calculated from them; Soro calculates, and says what does not add up — with the row and the
reason.

```soro
table 注文 from orders.csv
  key 番号
  col 数量 : int

table 商品 from products.csv
  key コード
  col 単価 : 円

table 明細 from 注文
  join 商品 on 商品コード = コード
  col 金額 = 数量 * 単価
  col 月 = 日付.yearMonth
  total 金額

pivot 月別 from 明細
  rows 名前
  cols 月
  cell sum(金額)
  col 計 = sum(金額)
  total cell, 計

check sum(月別.計) = sum(明細.金額)
```

- **From a CSV file to a pivot in one touch**: the Σ button at the top right of a grid opens the
  file's book with its preview, and makes one with a pivot when there is none.
- **The preview is a grid too.** A cell typed in it goes to its row of the CSV file; a pivot is
  put together from lists over it; a click leads to the line of the book that says the column.
- **Tables made from tables**: `where`, `sort`, `join`, `pivot`, and `view` and `chart` to show
  them.
- **Units are part of the numbers**: `円` and `人日` do not add up by mistake, and an empty cell
  is not zero until the formula says what it counts as.
- **Export to Excel**: a workbook of formulas — tables, structured references, named cells —
  that calculates the same by itself.

## Let an AI write it

A book is text an AI can read and write whole; the engine tells it what is wrong and where, and
the checks stay in the file to catch the next mistake.

- In **VS Code's chat**, Soro's MCP server is offered as a tool as soon as the extension is
  installed (VS Code 1.101 or later).
- For **Claude Code**, run the command **Soro: Add the MCP Server to Claude Code**.

## Requirements

Nothing else to install: the extension carries its own language server and MCP server.

Soro speaks the language VS Code speaks (Japanese with the Japanese language pack); the setting
`soro.language` says otherwise.

## Not there yet

This is a preview.

- Putting a column in or taking one out is refused for a file over 256 MB (rows, cells, filters
  and sorts have no such limit).
- Of a large CSV file (over 16 MB) a book reads only the columns it speaks of; the others are
  shown but not checked.
- It was made and tried on Windows; macOS and Linux are built and tested by machines only.

## More

- [How to write a book](https://github.com/yotsuda/soro/blob/main/docs/GUIDE_FOR_LLM.md) — the whole language (the guide an AI is given)
- [Samples](https://github.com/yotsuda/soro/tree/main/samples)
- [Issues](https://github.com/yotsuda/soro/issues)

Apache License 2.0.
