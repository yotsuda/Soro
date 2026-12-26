# お客様のログを、zip から回答まで

テクニカルサポートの方へ。お客様からログの zip が届き、回答の期限がある。この文書は、1 件の問い合わせを、最初の
コマンドから、送り返すページまで通します。下に書いたものは、どれも書いたとおりに `soro` のコマンドで実行した
ものです。同じ本は VS Code でも開けます（プレビューに表・印・ページが出ます）。AI に書かせることもできます
（[With an AI](../README.md#with-an-ai)）。

（English: [SUPPORT_LOGS.md](SUPPORT_LOGS.md)）

問い合わせ: `case-12345.zip` に、エージェントのログ（3 ファイル、順に書き継がれたもの）、サービスのログ（別の
書式、UTC）、マシンのイベントログを CSV に書き出したもの（Shift_JIS）が入っている。お客様は「午後にエージェントが
しばらく止まった」と言っている。

## 0. 入れるもの

拡張 [Soro CSV and Log Spreadsheet](https://marketplace.visualstudio.com/items?itemName=yotsuda.soro) を入れます
（`code --install-extension yotsuda.soro`）。ほかに入れるものはありません。`soro` コマンドも一緒に入ります: VS Code で
ターミナルを開けば（「ターミナル: 新しいターミナルの作成」）、下のコマンドがそのまま動きます。VS Code を使わないときは、
[Releases](https://github.com/yotsuda/soro/releases) から自分の OS のアーカイブを取り、そのフォルダを PATH に足します。

VS Code では、最初の 1 手は右クリックでもできます: エクスプローラーで zip を右クリックし、「この中身を読む Soro の本を作る」。

## 1. コマンド 1 つ: zip の中身と、それを読む本

```
soro new case-12345.zip
```

手で展開するものはありません。Soro は zip の中身を見て、隣に `case-12345.soro` を書き、計算して、概観を見せます。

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

エージェントは 37 分間、何も書いていません。概観は、沈黙の直前の行がどのファイルの何行目かも言います。ほかに、
行を重さ（レベル）ごと、言っていることの形ごとに数えます（`Job 9 completed in 9 ms`: 845 行）。初めて見るログは、
まずここから読みます。

Soro が書いた本は短く、自由に書き換えられます。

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

- **`mask secrets`** があるのは、エージェントのログが URL にトークンを書いているからです。本を見せる所では
  どこでも `?token= ‹secret›` と出ます: プレビュー、問いへの答え、書き出したもの、AI に渡るもの。ファイルは
  書き換えません。
- `format` が読まない行（スタックトレース）は、上の行に付いたまま残ります。行の始まりの形をしているのに
  読めなかった行は、捨てずに数えて言います。

## 2. 本が知りえないことを言う

概観は警告で終わっていました。サービスは時刻に `Z` を付けて書き、ほかはゾーンを書いていないので、そのままでは
起きた順に並びません。お客様のマシンは日本にあります。`book` の下にそう書きます。

```
book "case-12345"
  zone +09:00
```

これで、サービスが `05:02:05Z` に書いた行は 14:02:05 に、エージェントの同じ時の行の間に並びます。

## 3. 見つけたことを本に残す

```
pair silences from all
  by source
  time time
  gap since to until over usual
  col length = until - since

mark outage = largest(silences where source = "agent", length)

check count(service where message has "timed out" during outage) > 0
```

沈黙は 1 行です: 前の行、後の行、長さ。`outage` は、エージェントのいちばん長い沈黙を、手で打った時刻ではなく
「何であるか」で名指します。だから同じ行が、次のお客様のログでもそれを見つけます。check は結論を言い、
成り立たなくなれば、その行を添えて外れます。

問いは、本を変えずに尋ねます。

```
soro query case-12345.soro "all show time, source, level, message around outage.since within 30s"
soro query case-12345.soro "all show count() by source, level"
```

## 4. 回答: 数はログから引用する

```
page answer
  # 調査結果

  {{ text(outage.since, "M月d日 HH:mm") }} から {{ outage.length }}、エージェントがログを書いていない時間がありました。
  その間に、管理サーバーへの接続がタイムアウトしています（{{ count(service where message has "timed out" during outage) }} 回）。

  {{ all show time, source, level, message around outage.since within 30s }}
```

`{{ }}` の中は、ログから計算されます: 「3月2日 14:02 から 37min 43s … （31 回）」。手で写すものが無いので、
写し間違いもありません。

```
soro export case-12345.soro answer.md --tab answer
soro export case-12345.soro answer.pdf --tab answer --evidence --sources
soro export case-12345.soro case.xlsx
```

- 返信に貼るなら Markdown。添付するなら PDF、1 つの HTML ファイル、Word 文書。
- `--evidence` は、ページが拠っている行を、ファイルに書かれたとおりに、前後の行と場所（`Agent2.log:1536`）を
  付けてページの後ろに置きます。開発者が最初に求めるものです。`--sources` は、数のそれぞれに、何から計算したかの
  脚注を付けます。
- Excel のブックは、Soro を持たない人のために、数式で同じ計算をします。ただし、伏せたものがある本（この本のように、トークンが見つかった `mask secrets`）のブックは、表示どおりの値だけで、数式を持ちません（伏せたセルの上の数式は、伏せた文字で計算してしまうため）。CSV も伏せて書きます。

## 5. 次の問い合わせ

本は、このログの読み方そのものです。次のお客様には、本を写して 1 行だけ変えます（`folder "case-12399.zip"`）。
または、製品のログの読み方を 1 冊にまとめます。その本は、読むフォルダを名前で言うだけで、場所は言いません。

```
table agent from logs "logs/Agent*.log"
  format "[{time:datetime}] [{level:level}] {message}"
```

問い合わせごとの本がそれを取り込み、場所を言います（共通の本は、単独では読むフォルダが無く、そう言います）。

```
use "../common/product-logs.soro"
folder logs "case-12399.zip"
```

お客様が、製品の書くログを全種類送ってくることは稀です。共通の本では、ファイルが無いこともある表の名前の後ろに `?`
を付けます。その種類のログが無い問い合わせでは 0 行の表になります（列は、`format` が名付けるものと、表の下に書いた
`col 名前 : 型`）。`?` の無い表がファイルを 1 つも見つけなければ誤りです。パターンの打ち間違いを「送られてこなかったログ」
と取り違えないためです。

```
table agent? from logs "logs/Agent*.log"
  format "[{time:datetime}] [{level:level}] {message}"
```

送られてこなかったログについてのページの主張（ファイルの無い表への `{{ check … }}`）は、✓ でなく `–` になり、警告（SR284）
が出ます。0 行の上で成り立つだけで、ログは何も裏づけていません。その問い合わせの回答からはその文を外すか、ログが無かったと書きます。

製品の新しい版が、書式の読めない行を書くようになったら、Soro は読めなかった行の数を言い、最初の 1 行を見せます。
共通の本を 1 度直せば、全員の分が直ります。

## お客様のログを AI に渡す前に

Soro 自身は、どこにも何も送りません。AI と使うときは、Soro の道具が答えたもの（数行、件数、所見）が会話の一部に
なり、AI の提供元に届きます。お客様のデータでそれが許されるかは、契約と会社の決まりが決めることです。Soro は、
決めるための材料を用意しています。

- `mask secrets`。まったく見せてはいけない列には `mask 列`。
- `SORO_MCP_RECORD`: AI に渡した答えを、すべて一字一句そのまま記録します。
- AI なしでも全部できます: 上のコマンドと、VS Code で開いた同じ本。

セキュリティの審査のために、Soro が何を読み、書き、実行するか: [SECURITY-REVIEW.md](SECURITY-REVIEW.md)。

回答する前に確かめてください。返信の中の数は、お客様のファイルのその行まで 1 クリックです（問いの `at`、
書き出しの `--evidence`）。開いて見ます。
