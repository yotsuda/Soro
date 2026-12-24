# 引き継ぎ

## 0. 始めるとき

1. このファイルと `docs/DESIGN.md` を読む。
2. すぐ下の「いま」が今の状態と残っていること。§1 と §2 は、書いた日のスナップショットと経緯。テスト数は実物で確かめる。
3. push はユーザーが行う。こちらからは push しない。
4. 機能と文法は、使う側の AI が決めて DESIGN に記録する（2026-12-05 ユーザー:「あなた自身にとって便利で、
   あなたが使いたいと思えるものにしてほしい」）。製品の向きが変わるときだけ、短く案を見せる。
   実装の途中で設計に関わることに気づいたら、進める前に相談する（2026-12-05 ユーザー）。
   **実装の手間を、見送る理由にしない**（2026-12-13 ユーザー:「これは、あなたが使うための道具だから、あなたが使いやすい形にして
   ほしい。実装のコストはコストとして計上しないで」）。選択肢を比べるのは、使う側にとっての良し悪しと、動かすときの重さ（速さ、
   メモリ）。見送ってよいのは、書き方が 2 通りになる、黙って違う意味になりうる、誤って出すぎる、既存の本の答えが黙って変わる、
   のような理由だけ。「まず安い形を入れて様子を見る」を、手間を理由に勧めない。
   **向きを決めてからと置いた機能でも、背負う借金（性能の劣化、保守の難しさ）が無く、払うのが実装のコストだけなら実装する**
   （2026-12-15 利用者）。先に借金になる所（`GetCell` などの熱い道、増分の計算の使い回し、`NumberValue` のような芯の型）を
   調べ、避ける形を選んでから作る（例: §11.201・§11.202）。避けられないときだけ、その中身を添えて聞く。
5. 後方互換のコードは入れない。
6. 拡張を VS Code に**入れる**（`tools/Package-And-Install.ps1`）のはユーザー。こちらは `-NoInstall` で VSIX を作るまで。
   拡張を**試す**のは、こちらでできる: `tools/Test-Extension.ps1`（別プロファイルの VS Code で走り、何も導入しない）。
7. 速さを測るときは、ユーザーに静かな時間を頼み、CPU の負荷を見てから測る。`dotnet run -c Release --project Soro.Bench`。
8. 行番号で文書を直すときは、下の行から先に直す（上を直すと下の行番号がずれる。2026-12-05 に DESIGN を 1 度壊して戻した）。
9. 試用の記録（ほかのセッションが Soro で書いた本、フィードバック、依頼と答え）は、公開しない repo **Soro-Lab**
   （`C:\MyProj\Soro-Lab`、github `yotsuda/Soro-Lab`、private）の `trials/` にある。DESIGN の「ほかのセッションの N 回目」が
   `trials/rNN_…/`。新しい回は、そこにフォルダを作って入れ、`trials/README.md` の一覧に足す（足し方は Soro-Lab の README）。
   開発機のログを読んだものなので、この repo（公開）には入れない。r42（2026-12-13）まで対応した。
10. **フィードバックの一覧は Soro-Lab の `feedback/README.md`**（`C:\MyProj\Soro-Lab\feedback\README.md`。2026-12-14 利用者:
    「適宜、ここを見て、対応を進めて」）。c01 からは、指摘 1 件が 1 ファイル（`open/` が未対応、`done/` が対処済み・見送り）。
    始めるときと区切りごとに「未対応」を見て、対応を進める。閉じるときは `tools/Close-Feedback.ps1`（`design` に DESIGN の節、
    `commit` に Soro のコミット。見送りも `done/` へ、`design` に理由）。一覧は `tools/Update-FeedbackIndex.ps1` が作り直す。
11. **セッションの最後には必ず**、このセッションで続けるほうが有利か、締めて次のセッションで取り組むほうが有利かを、理由を添えて
    報告する（2026-12-15 利用者）。続ける利点も必ず数える。「区切りがよい」「次は利用者の判断待ち」は理由にならない。
    締めを勧めるときは、先に会話の中にしかない知識をここか DESIGN に書き出す。
12. **始めるときに CI を見る**: `gh run list --limit 5`。赤なら `gh run view <id> --log-failed` で、ほかの仕事より先に直す。
    push は利用者なので、こちらは push の結果を見ない限り知らない（2026-12-14〜16 の 4 回の push が赤のままだった: DESIGN §11.250）。
    **手元は .NET 10・Windows・日本時間、CI は .NET 11（`RollForward=LatestMajor` とランナーのイメージ）・3 つの OS・UTC**:
    手元で全部通っても CI で落ちうる。数を double から decimal に戻すときは `Workbook.OfDouble`（`(decimal)d` を書かない）。
    ファイルの共有（`FileShare`）は Linux・macOS では `None` だけが排他。
    テストの一時フォルダはプロセスごと（`%TEMP%\soro-tests\<pid>-<起動時刻>`、終わったプロセスのものだけ消す: 2026-12-21）。
    前は 1 つのフォルダを消し合い、2 つ同時に走らせると偽の食い違いが出た（2026-12-16）。ただし同じ構成のビルドの最中に
    別のテストを走らせない（`dotnet test` がビルドする: 同じ bin を書き換える）。
    **ランダム編集は `tools/Run-RandomEdits.ps1 -From N`**（1 度ビルドし、論理芯 − 4 個（この機械で 20）のテストのプロセスが、
    （本 × 持ち方 × 回）の仕事を早い者勝ちで取る。6 回 × 24 手・468 回が 3 分、ピークのメモリは 14 GB ほど。`-Runs 24` で 1 度に多く回すと、
    最後に残る多くの行の本の 1 回の待ちが薄まる。2026-12-22）。
    **コミットの前の全テストは Release でも回す**（`dotnet test Soro.Tests -c Release`。CI と同じ）。Debug のテストは名前の見張り
    （`NamesAgainstRows`）が誤りと言った式を行でも計算し直すので、増分の記録の漏れが隠れる: 2026-12-17 に CI だけ赤になった（DESIGN §11.274）。

## いま（この節は日付の順の記録。**今の状態はいちばん下の日付の項**: 2026-12-24 の時点で、版は 0.4.0 の用意、DESIGN は §11.430 まで、試用は r126 まで、コードレビューは 2026-12-24 のものまで対応。ランダム編集の次の番号・未 push のコミット・見ていないものは、最後の 2〜3 項に書いてある。節の頭のほうは 2026-12-15 からの経緯）

**0.2.0 の後に入れたもの**（DESIGN §11.176、`CHANGELOG.md` の `## 0.2.1`。版の番号は仮で、タグを打つ利用者が決める）: 外からのコードレビュー（`~\Downloads\Soro v0.2.0 コードレビュー.md`）の優先 6 点のうち 5 点と、Soro-Lab の `feedback/` の c01 の 8 件のうち 6 件（F0001・F0002・F0005・F0006・F0007 と F0008 の 1）。その後、c01 の残り（DESIGN §11.177）: F0004（集計の中の `around ROW within 100ms`）、F0008 の 2（inspect が「時刻の行が `{` だけで終わる」と言う）、F0009 のうち Markdown（`soro_export` の `tab`、`soro export --tab`。核は `TabExport`、言語サーバーの `soro/exportTab` も同じものを呼ぶ）。さらに §11.178（本の `zone` は本全体の時計）、§11.179（グラフを絵で。プレビューの Export でも）、§11.180（ランダム編集の食い違い 4 つ）、§11.181（保存・solve・CSV の書き出しを、メッセージを読む所から外した）、§11.182（試用 r43 の指摘）、§11.183（本の書き出しも裏で。絵が「chart:」の行に代わる）、§11.184（計測データの試用 r44・r45 の 1 回目: `sqrt`・`^`・`pi()`・`exp`・`ln`・`log10`、数の見せ方、solve の根）、§11.185（`col 名前 from "見出し"`: ファイルの列に式で書ける名前を付ける）、§11.186（線と点は、数の列の上では数のある所に描く。`kind scatter`、`line 列`、`title`・`xlabel`・`ylabel`）、§11.187（秒は数の単位、時間の長さと出会えば同じもの。単位のべき乗は m² と見せ、`m2` も `m²` も同じ）。テストは 1,458 件（この機械で。2026-12-14、§11.187 の後）。e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は 47 項目が通った（同日、§11.187 の後。種類の順に `scatter` が入った）。`tools/Check-Xlsx.ps1` はサンプル 17 冊・数式 14,563 個が Excel と一致（同日。ただし §11.182 より前に回したもの: **§11.184〜§11.187 の後は、サンプル全体では回していない**。秒の式だけ、試しの本 1 冊で実物の Excel と突き合わせた: §11.187。`sqrt`・`^`・`pi()`・`exp`・`ln`・`log10` の式は実物の Excel で確かめていない）。プレビューの新しい図（数の軸、`scatter`、軸の言葉）は、画面では見ていない（書き出した PNG は見た）。手引き（`GUIDE_FOR_LLM.md`・`TASKS_FOR_LLM.md`）と `soro_export` の説明を直した: MCP サーバーを作り直して入れ直すまで、AI には古い手引きが見える。**答えが変わる本**: 型を書いた時刻の列をゾーンの違う元と合わせていた本、`countDistinct` で型や単位の違う値を数えていた本。

**回帰 `fit` を入れた**（DESIGN §11.188、Lab の F0026。2026-12-14 の続き）: `fit NAME from TABLE`（`y`・`x`・`where`・`through origin`・`weight`・`by`）、`.slope` ほか、`.at(x)`・`.xAt(y)`、名前だけで線の言葉、SR308（線が無い）、SR309（点の範囲の外を読んだ: 警告）、`kind scatter` の `fit NAME`、Excel へは SLOPE・INTERCEPT・CORREL・RSQ・LINEST。補完・Ctrl+クリック・ホバー・色付け（VSIX の作り直しが要る）。見本 `samples/measure`（kit のデータ。answers.md と同じ値）。手引き: `write` の 6.1、`tasks` に「Measurements」の節（F0037 の一部）。テストは 1,500 件 + FitTests ほか（この機械で全部通った）。実物の Excel: サンプル 18 冊（measure を含む）と試しの本が全部一致。§11.184 の `sqrt`・`^`・`pi()`・`exp`・`ln`・`log10` も実物で一致。**書き出しの前からの不具合を直した**: 大文字・小文字だけ違う列（`t2` と `T2`）の表は Excel が開けなかった（後の列を `T2 (2)` に）。**ランダム編集の番号 96・98・102 で出た前からの食い違い**を直した（所見の「'商品' is a column of …」が、表を作った順で変わった。先に作る表だけを挙げ、どれが先に作る表かを事実 `MadeFirst` として記録する: Workbook.Units.cs の `InOthers`）。ランダム編集は 109 まで使った（直した後、104〜109 の 6 回 × 24 手・414 回が全部一致。2026-12-15）。その後はコードレビューの節（下）。

**次にすること**

- **2 回目のコードレビュー（Lab の `reviews/20261214-2nd/`）の A・B・D〜I は済み**（2026-12-15、DESIGN §11.191、CHANGELOG の 0.2.1）。A・B（editRows がデータを壊す）、D（`-` で終わる文字クラス）、E（`within` が尋ねる行の列）、F（偽の SR215）、G（読み直した文字コード）、H（`mask` の漏れ 3 つ: 誤りの文、`upper(pin)` の列、伏せた鍵の行）を直し、I（`OfAsker` を `Find` に）を揃えた（I の食い違いは再現できなかった）。テストは 1,533 件が通った。ランダム編集は 110〜115（A〜G の後）と 116〜121（F・H・I の後、結果は下）、122〜127（§11.201 の後: 下の「同じ日の続き」）。`ScalingProbeTests` は回していない（E は速い道の判定を狭めたので、静かな窓で回す）。Lab の status.md は更新した。
  - **J と「前回の残り」も済み**（2026-12-15、DESIGN §11.192・§11.193、CHANGELOG の 0.2.1）。J: 一時ファイル名を書き手ごとに（`PutInPlace.Write`・`Beside`、`Flush(true)`、死んだプロセスの残りを消す）、`Exported.Record` の DoNotVerify、推測の正規表現に 1 秒、DigitRun の後読み、パイプを開かない、LSP の `Document.Look`、開発ビルドの写しを globalStorage に、`in (…)` は 500 個まで。**合わせて見つけた前からの不具合**: Excel への書き出しが長い式（`or` 300 個ほど）で Stack overflow になりプロセスごと落ちた（`ExcelFormula.Deep` で値に）、`or` の並びが `OR(OR(…))` と 64 段を越えた（1 つの `OR(…)` に）、8,192 文字を越える式（値に）。前回の残り: 桁あふれはそのセルの SR303 に、全角の数字の日時、`2027-13`、フィルタの `"1,5"`、控えの int あふれ、CSV の守りに TAB と CR、ページの表の `00123`、書き出しのメモリ切れ。テストは 1,545 件、e2e は全部通った、`Check-Xlsx` は試しの本（`in` の 70 個・400 個ほか）が一致（サンプル全体では回していない）。ランダム編集は回していない（増分の作りは触っていない）。Lab の status.md は更新した。
  - **残り（利用者に聞くもの）**:
    1. ~~`release.yml`~~: `-p` は外した（利用者が了承、2026-12-15）。Publish を別のジョブにするのは見送った（DESIGN §11.192）。次のリリースで、公開が今までどおり通ることを見る（`VSCE_PAT` を環境変数から読む）。
    2. ~~データの列の 16 桁以上の数（ID）~~: 利用者が「言うだけ」を選び、入れた（DESIGN §11.194: `soro_inspectFile` と書き出しの所見が `: text` を勧める。整数だけ）。
  - **残り（直していない）**: レビューの指摘は無い（§11.208〜§11.211 で済み）。ほかに: ~~`ScalingProbeTests` を静かな窓で~~ 回した（§11.214: 行 × 行は無い）。`%TEMP%\soro-lsp-shadow` はこの版ではもう使わない。ただし入れてある Marketplace の 0.2.0 の拡張が今も書く（2026-12-15 に今日の時刻で見た）: 次の版を入れた後に消す。
  - **測った（2026-12-15、DESIGN §11.214）**: フィルタと開くのは変わらない。書くのは 1 回 0.6〜1 ms 増えた（`Flush(true)`、このまま）。以下は測る前の記録: 遅くなりうるのは 3 か所（どれも小さいと見込むだけ）。(1) 本・書き出し・巻き戻しを書くときの `Flush(true)`（`PutInPlace.Write`: MCP の `soro_proposeBook`・`soro_editRows` が本を書く 1 回ごと。CSV の保存は前から）。(2) グリッドのフィルタの数の条件で、セルごとにコンマの有無を見る（`CsvStore.View` の `Number`、`Workbook.CommasInThrees`: 600 MB の列で何千万回通る。README の「フィルタ 0.2〜0.35 秒」）。(3) CSV を開く・保存するときに、同じフォルダの `<名前>.*.soro-saving` を探す（`PutInPlace.Sweep`）。測るなら (2) と (1) を、`96de825`（直す前）と今とで、静かな窓で交互に。ほかの変更は費用がほぼ無いか速くなった（DigitRun、`[0-9]`、桁あふれの `try`、長さ 0 のファイルを開かない）。

- **kit を回して fit を確かめた（Lab の r46、2026-12-15、DESIGN §11.189）**: 数は answers.md と同じ。r44・r45 の回り道は消えた。F0026 は閉じた。r46 の指摘で直したもの: `xAtError`・`inRange`（F0043、閉じた）、消えた所見の `line 0`（F0042、閉じた）、SR302 が換算の式を言う（F0040 の一部）、数の軸の単位を軸に 1 度（F0044 の一部）。
- **単位の換算 `長さ in m` と行の中の集計 `avg(a, b, c)` を入れた**（2026-12-15、利用者が勧めの案を選んだ。DESIGN §11.190、F0040・F0027）。型は今も換算しない（SR302 が `in` を言う）。unpivot は作っていない。
- **F0038（r44・r45 の小さなこと 10 項目）を済ませて閉じた**（2026-12-15、DESIGN §11.195、コミット `2071cd6`）: `warns:` を検算と別に数える（グリッドも）、名前なしの `soro_solve` は全部を順に解く（同じ値を vary する 2 つは断る）、SR216 が他の言語の関数名に書き方を言い一覧は 1 度だけ、表の下の `mark` は計算できない列の誤りを繰り返さない、書き出したページは成り立った主張の ✓ を書かない、ページが引かなくなった図の絵を `.files` から消す、`soro_query` にコンマで複数の式、`show: "findings"` の後も主張を数える、「No page yet」の文面。全テスト 1,561 件が通った。**見ていないもの**: グリッドの頭の「警告 1 件」（`grid-harness.html` で画面を見ていない。e2e も回していない）、MCP サーバーを作り直して入れ直すまで AI には古い `soro_query`・`soro_solve` の説明が見える。
- **同じ日の続き（2026-12-15）: F0035・F0036（§11.196）、F0033（§11.197）、F0034（§11.198）、F0041（§11.199）、F0044（§11.200）を済ませて閉じた**。inspect が空のセルの行と「同じ行の似た列の中で離れた値」を言い、フォルダの答えにも各ファイルの `!` を出す。SR268・SR270 の案を時刻の無い本に合わせ、何に出るかを言い、データでない数は `{{ "20 倍" }}`。**新しい所見 SR272**（本のデータの単位がついた手書きの数。キーの値は除く）。scenario で check が成り立たないだけなら SR252 は情報に、scenarios の表に `checks hold` の行、ページで `{{ g in SCENARIO }}`。行を並べる `show` に `"見出し" = 式`。計測の手引きに `0.5s in s` ほか。図に `xmin`・`ymin`・`legend`（プレビューと絵の両方。絵は PNG で見た、プレビューは画面で見ていない）。全テスト 1,570 件が通った（§11.200 の後）。e2e・`Check-Xlsx` は回していない（書き出しの式は触っていない。ページの Markdown は変わった: §11.195 の ✓）。
- **F0028（`exclude`、§11.201）と F0029（`places`・`sig`・`{{ A ± B }}`、§11.202）も入れて閉じた**（2026-12-15、利用者:「背負う借金が実装のコストだけなら実装して」）。借金を避ける形にした: 除外は表のセルの唯一の入口 `GetCell` で空にし、`exclude` の行は表の形（Shape）に入れ、除いたセルを読む計算は条件の列も読んだと記録する（増分の突き合わせテスト 5 通り）。桁は数に持たせず、名前（列・値）の見せ方にした（`NumberValue` に手を入れない）。全テスト 1,593 件。プレビューの取り消し線は画面で見ていない。
- **F0037（手引きの大きさ、§11.203）と F0031（PDF、§11.204）も閉じた**（2026-12-15）。手引き: `write` からログだけの節（3.2・3.3・3.7・3.9）を `write:logs` に分け（見出しは残る）、`write:all`、`tasks:measure`。`write` は 61k 字。PDF: 利用者が「HTML＋ブラウザで PDF」を選んだ。page の `output` が `.html` なら 1 つの HTML（図は SVG で埋め込み、印刷用 CSS、文の生の HTML は文字に）、`.pdf` ならそれをこの機械の Edge・Chrome・Chromium の headless で印刷（別のプロファイル、`SORO_BROWSER`）。**新しい依存 Markdig 1.6.0**（`Soro.Core`、THIRD-PARTY-NOTICES に書いた）。プレビューの Export に PDF と HTML（`soro/exportTab` の `as`）。全テスト 1,597 件、e2e は全部通った（HTML と PDF の 1 手を足した）。**e2e の前に `npm run build` を自分で回す**（`-Build` はサーバーだけを作る: 古い `out/extension.js` で 1 度落ちた）。**見ていないもの**: macOS・Linux での PDF と Chrome での印刷（Edge だけで通した）、配布の形（release の zip・VSIX）に Markdig.dll が入ること、MCP サーバーを作り直して入れ直すまで AI には古い手引き・説明が見える。
- **Lab の `feedback/open/` の残りは F0018 だけ**: 利用者が決めた（2026-12-15:「絵は文中に埋め込まず、添付で十分。AI が自動で投稿できればよい」）。`attachCharts` を入れた（§11.212、`df83374`）。**実物の Slack では未確認**: 開発機は private で仕事の Slack に投稿できないので、利用者が別の PC で Soro-Lab の `kits/slack/README.md` の手順で確かめる。結果が F0018 に書かれたら、見て閉じる（直すものがあれば直す）。その PC の MCP サーバーは `df83374` 以降が要る。
- **同じ日の続き（2026-12-15、このセッション）**: ランダム編集 122〜127（6 回 × 24 手、69 件、40 分）は全部一致（§11.201 の `exclude` の後）。**次は 128 から**。§11.205（時間の長さと s の数が混ざった列を Excel へ s の数で。式も列の全部の行を見て読む）、§11.206（散布図の fit の線を、点の外は点線で軸の端まで。絵は PNG で見た、プレビューは画面で見ていない）、§11.207（本が計算できなかった式のセルを書き出しの注で言う: 空は Soro で SR301、Excel で 0。`Check-Xlsx` で見つけた前からの食い違い）。全テスト 1,600 件、e2e は全部通った。**`Check-Xlsx` はサンプル 18 冊（§11.184〜§11.207 の後）と試しの本（混ざった列、`exclude`・`places`・`sig`）が全部一致**（`exclude` の本で食い違う 2 つは §11.207 の、本が誤りのセル）。続けて §11.208（レビューの中 12: Excel への書き出しをシートごとにファイルへ直に。100 万行 × 9 列でピーク 2,034 MB → 1,307 MB、中身は 1 文字も違わない。`Check-Xlsx` 全サンプル一致・修復なし、全テスト 1,600 件）。§11.209（レビューの中 10: セルを変えるとき変わった行だけを書き直し、壊れたバイトを持つ行そのものを変えるときは断る。全テスト 1,601 件、e2e 全部通った）。§11.210（レビューの中 11: フィルタ中の散らばった行の削除と ReplaceAll を 1 回の SpliceAll に、時刻順でない表の `first/last(… after)` を区間の最小・最大の木で。**速さは測っていない**: 静かな窓で `ScalingProbeTests` に時刻順でない `first(t after 時刻)` を足して見る）。§11.211（ほかが書き換えたファイルで保存できない変更は「変えた行をコピー」で残す。行を足し引きする変更も前後の同じ行は書き直さない。知らせとボタンは画面で見ていない）。全テスト 1,603 件、e2e 全部通った。
- **同じ日の続き（2026-12-15、次のセッション）**: ランダム編集 128〜133（6 回 × 24 手、69 件、21 分）。133 の estimate.soro だけ 3 件が落ちた: 表を指す列のピボットの組が、源が 0 行のとき指す表の行の数を記録していなかった（前からの不具合。§11.213、`ded3a02`）。直して 133 の 17・18 手は通った。128〜133 を通しでは回し直していないが、直した後の 134〜139（6 回 × 24 手、69 件、22 分）は全部一致。**次は 140 から**。§11.212（`attachCharts`）。全テスト 1,605 件。e2e・`Check-Xlsx` は回していない（書き出しの式にも拡張にも触っていない）。MCP サーバーを作り直して入れ直すまで、AI には `attachCharts` も新しい手引きも見えない。
- **同じ日の続き（2026-12-15、その次のセッション）**: §11.215（solve を止められる: `Solver` が `CancellationToken` を取り、LSP の `soro/solve` は `$/cancelRequest`、VS Code は取り消しボタンつきの通知、MCP は要求の取り消し。止めたら何も書かない。時間の上限は置かない）。全テスト 1,607 件、e2e 全部通った。**VS Code の通知と取り消しボタンは画面で見ていない**。MCP 経由の取り消しも実物では試していない（コードは `cancel` を渡すだけ）。§11.216（計算のゲートの見捨て道: やめろを言って 10 秒たっても止まらない計算は置き去りにし、ゲートを放す。その本の次の計算は前の版なし・新しい読み口で一から。同時に 2 つまで。SR190 で言う。全テスト 1,608 件、e2e 全部通った）。**これでコードレビューの残りの「計算のゲート」と「solve」は済み**。§11.217（CSV の引用符の 2 つの実装の食い違い: プレビューから CSV の行に書く所が、読み手と違う規則（どこの `"` でも引用）とコンマ決め打ちで行を分けていた。`5",6",x` やセミコロンのファイルで、セルでなく行の終わりに足していた。`Csv.Spans` を読み手と同じ規則に、区切りは本が読んだもの。**答えが変わる本**: 本の行のセルの途中の `"`。全テスト 1,613 件、e2e 全部通った）。最初のレビューの残り（DESIGN §11.176 の終わり）で、まだのもの: ファイルの同一性（長さと時刻）、`_databases` の上限と大小文字、構文の診断コードの粒度と列位置、`sort`／`mask`／`rows` の途中までの反映、webview の SVG の `style`、postMessage の検証、拡張の起動失敗時の扱い。**レビューの原文は Soro-Lab の `reviews/20261214-v0.2.0/Soro v0.2.0 コードレビュー.md`**（ごみ箱にあったものを Soro-Lab のセッションが置いた。その前のレビュー 2026-12-12 も `reviews/20261212/`）。残りの在りか: ファイルの同一性と `_databases` は「5.」（ハッシュを併せて見るか、限界として書く）。診断コード・列位置、`sort`／`mask`／`rows`、webview（Lily# の楽譜の SVG の `<style>`・`style` 属性、postMessage の実行時の検証）、拡張の細部（言語サーバーが起きないと `activate` ごと失敗、`change()` が本の編集の成否を見ない、本を閉じても watcher が残る）は「中程度のもの」。「4.」の後半の競合と「中程度」の MCP の読み取りは §11.218 で見た（Look/Looked は済んでいた、「読込中」のままと `isError` を直した、query・explain の「読んだ」は §11.169 のまま）。直したら Soro-Lab の `reviews/README.md` の v0.2.0 の行を書き換える。
- **同じ日の続き（2026-12-15、その次のセッション）**: §11.218（大きな CSV の裏の読み込みが、IO 以外の例外で黙って止まり「読込中」のままだった → どの例外も `soro/store/read` で言う。MCP の失敗に `isError`: `BookTools.Failed` とフィルタ `MarkFailures`。mcp-sitter の実物で見た）。全テスト 1,614 件。e2e は回していない（拡張には触っていない。サーバーの 1 行だけ）。MCP サーバーを作り直して入れ直すまで、AI には `isError` が立たない。続けて §11.219（拡張の細部 3 つ: 言語サーバーが起きなくても拡張は立ったまま、`change()` が `applyEdit` の失敗を言う、閉じた本の `listedOf` の監視を外す）、§11.220（楽譜の SVG の `<style>`・`style` を楽譜の中と描き方の性質だけに、ページの知らせを `src/pageMessages.ts` の形で確かめる。e2e はページからの知らせをほとんど通らないので、単体テストと試験台で確かめた）。e2e 全部通った、`npm run unit` 14 件。§11.221（ファイルの同一性: 読む 2 秒前より後に書かれたファイルは、長さと時刻が同じでも次に読み直す（racy-git）。ハッシュは取らない。窓は `BookSources.RacyAll`、テストは 0。パスの比べ方を `Workbook.PathComparer` に: Linux では大文字小文字を区別、MCP の Outside も。`_databases` は 10,000 件で空に）。全テスト 1,615 件。ランダム編集は回していない（テストでは窓が 0、Windows ではパスの比べ方も前と同じなので、テストの中の動きは前と同じ）。**0.2.0 のレビューの残り（§11.176 の「直していないもの」）は 2 つ**: 構文の診断コードの粒度と列位置、`sort`／`mask`／`rows` の途中までの反映（どちらも「中程度」）。原文の在りかは「中程度のもの」の 3・4 項目め。診断コードを分けると、手引き・DESIGN 4 章・試用の記録に出てくる SR110 の意味が変わる: 分け方を決めたら手引きも直す。
  - **このセッションで分かった道具の使い方**: (1) e2e（`tools/Test-Extension.ps1`）は、ページから本当に送らせる知らせが `ready`・`rows`・`tab` くらいで、ほかはハンドラを直に呼ぶ。webview の受け取りを変えたら e2e では足りない。(2) 試験台で実際の知らせを確かめるやり方: `node test/serve.js 8765`（`editors/vscode` で、Start-Process で切り離す）→ Chrome で `test/grid-harness.html`・`test/book-harness.html` を開いて操作 → `window.__sent` に送った知らせが溜まる。拡張の TS をページで使うには `npx esbuild src/X.ts --bundle --format=iife --global-name=PM --outfile=out/test/pm.js` で束ね、ページに `<script src="/out/test/pm.js">` を足す（終わったら消す）。本の試験台の楽譜は、`book.texts` に ` ```lily# ` の文章を足して `withHtml(book); postMessage({type:'book', book})` で出る。(3) MCP の変更は mcp-sitter の `soro-dev`（`Soro.Mcp/bin/Debug`）で、`dotnet build Soro.Mcp` の後の次の呼び出しから新しい版になる。`isError` は結果が error として見える。
- **同じ日の続き（2026-12-15、その次のセッション）: 0.2.0 のレビューの最後の 2 つを直した。これでそのレビューは全部済み**（Lab の `reviews/README.md` も書き換えた）。§11.222（読めない行はどこまでも本に入れない: `sort`・`mask`・`hide`・`show`・`rows`・`vary`・`places`/`sig`・図の `fit`・元ごとの式の 9 か所。`WholeLineTests` は直す前の版で 5 件とも落ちることを見た）。§11.223（SR110 は行の言葉、**SR111 は読めない式**（読むのが止まった所の `From`・`To` つき: エディタの波線、`line 3 col 13`、JSON の `col`・`endCol`）、**SR112 は文章**。既存のテスト 18 件のコードを直した。続けて SR110 にも場所: 名前でない名前、`sort` の読めない 1 つ、知らない語）。全テスト 1,639 件、e2e 全部通った。CLI の文と JSON は実物で見た。**エディタの波線の位置は画面で見ていない**（e2e は範囲を見ない）。MCP サーバーを作り直して入れ直すまで、AI には古いコードが見える。ランダム編集は回していない（増分の作りは触っていない。`Statement.Read` の覚えは同じ場所を言うようにしただけ）。
- **同じ日の続き（2026-12-15、その次のセッション）: zip・`.gz` をそのまま読む（Lab の roadmap の E12、§11.224）**。0.2.0 のレビューが済み、Lab の `feedback/open/` が F0018（利用者の確認待ち）だけになったので、roadmap の 2026-12-15 の優先順位から取った（1 位の E1・E2 は通信の記録を取ってからの文書の話なので後に）。zip はパスの中のフォルダ（`from "case.zip/logs/*.log"`、`*.zip/**/*.log`）、`.gz` は中身のファイル（`from "app*.log*"`）。`Tools/Packed.cs` が `MadeFiles.Root` の `unpacked-<ハッシュ>/` に一度だけ展開し、読み手はふつうのファイルとして読む（熱い道は触っていない）。場所・`file()`・`path()` はアーカイブの名前（`case.zip/logs/Robot.log:120`）。`soro_inspectFile`・`soro inspect` は zip をフォルダとして、zip の中の 1 つ・`.gz` はそのファイルとして（下書きは zip を読む）。editRows とプレビューの編集は写しに書かない。全テスト 1,648 件（`PackedTests` 9 件を含む）。MCP は mcp-sitter の `soro-dev` で見た。**見ていないもの**: VS Code の見張りでアーカイブが書き換わったときの読み直し（e2e は回していない）、GB 級の zip の速さとディスク、macOS・Linux、補完の `case.zip/` を画面で。ランダム編集は回していない（増分の作りは触っていない）。MCP サーバーを作り直して入れ直すまで、AI には新しい手引きが見えない。
  - 続けて: 見張り（`Told`）の道でアーカイブを書き換えたときの読み直しを単体テストに（`PackedTests` 10 件）。**`floor` と `every 5min`（roadmap の E13、§11.225）**: `floor(時刻, 5min)` は枠の始まり（0 時から、1 日を割り切る刻みだけ）、長さ・数にも。ピボットの `rows 区間 = floor(時刻, 5min) every 5min` で空いた枠も 0 の行。格子に乗らない値は SR241 が丸め方を言う。Excel は `INT(ROUND(…))` の式で、実物の Excel で 204 個が一致。`FloorTests` 5 件。ランダム編集は回していない（ピボットの枠を埋める所に長さの枝を足しただけ）。VSIX の色付けは作り直しが要る。
- **同じ日の続き（2026-12-15、その次のセッション）: `soro check` を CI と cron で（roadmap の E15、E16 の土台。§11.226）**。本をいくつも・パターン（`"reports/**/*.soro"`）、終わりに「よく終わらなかった本」の 1 行、`--brief`（check と所見だけ）、`--strict`（警告も 1）、複数の `--json` は配列。手で確かめた（CLI のテストは無い）。全テスト 1,654 件（1 件 `CsvStoreShapeTests` の一時ファイルの数え方が別のプロセスと競い 1 度落ちた: 自分のプロセスの写しだけ数えるよう直した）。**E10 の残り（dotnet tool・winget での配布）は、利用者が「まだしない」と決めた**（2026-12-15。持ち出さない）。roadmap の次は E1・E2（通信の記録を取ってからのセキュリティの文書）と B2（xlsx の読み込み）。
- **同じ日の続き（同じセッション）: セキュリティの文書 `docs/SECURITY-REVIEW.md`（roadmap の E1・E2、§11.227）**。通信は `dotnet-trace` の System.Net の出来事で記録した（CLI・MCP・言語サーバーで 0。陽性の対照で見えることを先に確かめた。やり方は §11.227）。**見つけて直した前からの漏れ**: PDF を印刷するブラウザが、ページの `![](https://…)` を取りに行っていた → 書き出す HTML に CSP、ブラウザの裏の通信を止める旗。テストはローカルのポートで待って何もつながらないことを見る（CSP を外すと落ちるのを確かめた）。README から文書へつなぎ、「Not there yet」の古い 2 項目を直した。全テスト 1,655 件。脆弱性の届け出は、利用者の決定で GitHub の private vulnerability reporting を有効にし、直下に `SECURITY.md` を置いた。管理者の権限での pktmon の記録は取っていない。roadmap の次は B2（xlsx の読み込み）。
- **同じ日の続き（2026-12-15、その次のセッション）: Excel のブックを読む（roadmap の B2、§11.228）**。ブックはシートのフォルダ（`from "成績.xlsx/課題1"`、`from "提出/*/成績.xlsx/課題1"`）、`range B3:F40`、題が見出しになるのは断って `range` を言う、行はシートの行（`課題1:7`）、セルは Excel が見せる値（値の無い式は式そのもの）。`Tools/Sheets.cs`（依存は足していない: ZipArchive と XmlReader）、`Packed` が xlsx を zip と同じくフォルダに、行の場所は `Workbook.PlaceLine` ほか（`Headless ? line : line + 1` の代わり）。`soro_inspectFile` はシートごとに `range` を勧める。全テスト 1,660 件 + `SheetsTests` 6 件。実物の Excel 16 で作ったブックを CLI の inspect と check で読んだ。**見ていないもの**: MCP 経由（同じ `Inspector` だが、サーバーを作り直して入れ直すまで AI には古い手引き）、VS Code（補完の `range`、色付けは VSIX の作り直し、e2e は回していない）、ランダム編集（xlsx は合成の本に無い。増分は `SheetsTests` の 1 件で開き直しと比べた）、大きなブック（シートを全部メモリに読んでから書く: 数十万行で要るなら流す）。Lab の roadmap の B2 の状態は書き換えていない（Soro-Lab のセッションの仕事）。
  - 続けて（同じセッション）: MCP の `soro-dev` で inspect と proposeBook を通した（`soro_inspectFile` の説明に xlsx を足した）。**`formula(列)`**（§11.229: セルの式、手で書かれたセルは空。Excel のフィルの共有式は参照をずらして各セルの式に。実物の Excel の `FillDown` と上書きで確かめた）。inspect の下書きが日付と日時の混ざった列に `: datetime`、長さの列に `: timespan` を書く。`ext()` がシートで `csv` を返していたのを直した。`SheetsTests` 12 件。続けて e2e（全部通った）、大きなシートはセルの文字を一時ファイルへ出す形に（§11.229 の終わり。30 万行で 3 秒・ピーク 224〜279 MB、静かな窓ではない）。**残り**: 100 万行のシート、テーブル（ListObject）の名前で読むこと、VSIX を作り直して画面で `range`・`formula` の色と補完を見ること。
- **同じ日の続き（2026-12-15、その次のセッション）: 書き出したページの数に脚注（roadmap の E8、§11.230）**。`soro_export` の `sources: true`、CLI `--sources`、VS Code の設定 `soro.export.pageSources`（言語サーバーの `soro/exportTab` の `sources`）。核は `Workbook.SourcesOf`（`Workbook.Sources.cs`）と `CsvExport.Page(…, sources)`。引用ごとに `[^n]`、中身は式と、名指す値・列・fit・check・図・表をファイルまで。前の脚注のものは「see note 1」。MCP の `soro-dev` で measure の PDF を書いて見た（脚注が PDF の終わりに出る）。全テスト 1,670 件、e2e 全部通った。**見ていないもの**: VS Code の Export から設定を入れて書き出すところ（画面）、ログの本（パターンのファイル・`pair`・`gap`）での脚注の長さ。MCP サーバーを作り直して入れ直すまで AI には `sources` が見えない。roadmap の次は **E9（エスカレーション用の書き出し）**、その次に D1（共通定義の取り込み）。Lab の roadmap の E8 の状態は書き換えていない（Soro-Lab のセッションの仕事）。
  - 続けて（同じセッション）: **ページの後ろに拠りどころの行（roadmap の E9、§11.231）**。`soro_export` の `evidence: true`、CLI `--evidence`、設定 `soro.export.pageEvidence`。核は `Workbook.Evidence`（`Workbook.Evidence.cs`）。読んだファイル、check の結果、`mark` の行と check が成り立たない行（余白の `count(T where …) = 0`・`all(…)` は数えた行）を、ファイルの書いたとおりに前後 2 行と `>` つきで。例外のスタックは行のもの、ペアは始まりから終わりまで（終わりの行は書き出すときに源をたどる `EndOf`: 本の計算には足していない）、シート・伏せる表・ファイルの無い行はセル。40 行まで。PDF で見出しと塊が離れたので印刷の CSS を直した。`sources` も、元ごとの式の列（`all.took`）を言うように。MCP の `soro-dev` で `samples/tour/logs` を PDF にして見た。`PageEvidenceTests` 4 件。**見ていないもの**: VS Code の画面、大きなログ（GB）での速さ（ファイルを要る行まで頭から読む）。roadmap の次は **D1（共通定義の取り込み）**。
- **同じ日の続き（2026-12-15、その次のセッション）: 別の本を取り込む `use "共通/uipath.soro"`（roadmap の D1、§11.232）**。取り込む本の文を `use` の行の場所に差し込み、同じ `Reader` で読む（`BookParser.Read`、`BookTree.Used`・`UsedAt`・`Placed`）。ページ・文章・scenario・test・solve・`book` は取り込まない。ファイルはその本の場所から（読むときに丸ごとのパスに: `Reader.Placed`）、名前つきの `folder` と `zone`・`times`・`spans`・`colors`・`style` はこの本が言えばこの本の（2 冊が違うことを言いこの本が言わなければ SR110）。同じ名前は SR202 に「also at shop.soro:10」。所見は `use` の行に `shop.soro:12: …`。`BookSources.OpenBooks`（エディタの文字）・`WithBooks`、`BookInputs` が取り込んだ本の文字を持つ、LSP の `UsersOf`（開いた・打った・閉じた本を使う本を計算し直す）、`soro/book/files` の `books` と拡張の見張り（`soro`・`xlsx`・`zip`・`gz` を足した）、Ctrl+クリック、補完、`GridEditor.Elsewhere`（取り込んだ本の表の形・本に書いた行・印はプレビューから変えない。CSV のセルとこの本の `mark at` は通す）、solve は断る、scenario は取り込んだ本の値も与えられる、プレビューで押すと `use` の行へ（`LineShown`）。全テスト 1,687 件。MCP の `soro-dev` で書いて Excel にも書き出した。ランダム編集 140〜145（6 回 × 24 手、69 件、23 分）は全部一致。**次は 146 から**（見本 `samples/support` が増えたので、次の回はその分長い）。続けて手直し: 取り込んだ本の表の元は `prices.csv (of shop.soro)`（`TableDecl.Written`）、見本 `samples/support`（`reading.soro` と `case-0412.soro`）。e2e は全部通った。**見ていないもの**: VS Code の画面（取り込み先をディスクで変えたときの見張り、Ctrl+クリック、補完）、VSIX の色付け。MCP サーバーを作り直して入れ直すまで AI には古い手引き。
- **同じ日の続き（2026-12-15、その次のセッション）: AI なしの入口（roadmap の E4、§11.233、`a161b61`）**。`soro new FOLDER [BOOK.soro]` がフォルダの下書きを**フォルダの隣**に本として書き（中には書かない、上書きしない、パスは本から `folder "logs"`）、計算して `全体 overview` を見せる。ファイル 1 つなら、それを読む表の本。VS Code はエクスプローラーでフォルダを右クリック →「このフォルダの Soro の本を作る」（`soro.newFolderBook` → `soro.newBook` がフォルダも取る、言語サーバーの `soro/folderBook`）。`soro inspect` の文面は `soro` のコマンドを言う（MCP は今までどおり）。**合わせて直した前からの言い違い**: フォルダの中の xlsx と zip を「no text」と言っていた（読み方つきで言う。下書きの表には入れない）、`.gz` のログを読み飛ばしていた（その種類の表に入る）。全テスト 1,703 件、e2e は全部通った（フォルダの手順を足した）。**見ていないもの**: 右クリックのメニューを画面で（VSIX の作り直しが要る）、大きなフォルダでの進み具合の通知。roadmap の残り（順位の 9）: **E3 AI に渡した範囲の記録**、E14（人の手の試用、コードではない）。順位 7（計測データの試用をもう一度、品質管理か成績処理のキット）は Soro-Lab のセッションの仕事、8（D2 ブラウザ）はまず設計。Lab の roadmap の E4 の状態は書き換えていない。
- **同じ日の続き（2026-12-15、その次のセッション）: AI に渡したものの記録（roadmap の E3、§11.234）**。環境変数 `SORO_MCP_RECORD` がフォルダを言うと、MCP の呼び出しごとに `soro-mcp-YYYY-MM-DD.jsonl` へ 1 行（尋ねたこと、**答えの全文**、`sha256`、元の表の行の数とファイル）。既定では書かない。記録できない答えは渡さない（`isError`）。`Soro.Mcp/CallRecord.cs`、核は `Workbook.Calculated`（AsyncLocal）。`docs/SECURITY-REVIEW.md` の「A record of what reached an AI」、README の 1 文。`CallRecordTests` 4 件、mcp-sitter の実物で 2 行と fail-closed を見た。**見つけて直した前からのこと**: 無い表を言う問い（`全体 overview`）が「unexpected 'overview'」と返り `isError` も立たなかった → 本と同じ「unknown table '全体' (tables: …)」と誤りの印（`Workbook.Query` の入口の `NoSuchTable`）。見直しで直したもの: 記録できずに答えを止めたとき「呼び出しは済み、書くものは書いた」と言う（最初は「Not answered」だけで、AI が書き込みをやり直しうる）、`read` は答えが引いた表でなく計算した本の表全部（文書を直した）、無い表の文面を本と同じに（最初は新しい言い方を作っていた）、フィルターの中身を `CallRecord.Recorded` に分けてテスト。**利用者の確認が要る設計**: 記録できないとき答えを止める（fail-closed）と、答えの全文を残すこと。どちらも相談せずに決めた（利用者は 2026-12-15 に「直して」とだけ言い、この 2 つは今のまま）。続けて §11.235: `soro_query` の答えられなかった問いすべてに誤りの印（核の `Workbook.NotAnswered` と `No(why)`、問いの道の約 50 か所。全テストの問い 712 件を一時的な記録で調べ、印の 97 件は全部本当の誤りだった）。`soro_explain` も同じ形にした（§11.235 の終わり。無い表・値も問いと同じ文面で言う）。CLI の `soro query`・`soro explain` も、答えられなければ理由を標準エラーに書いて 1 で終わる（§11.236）。roadmap の残り（順位の 9）は E14（人の手の試用、コードではない）だけ。順位 7・8 は上のとおり。MCP サーバーを作り直して入れ直すまで、記録は使えない。
- **同じ日の続き（2026-12-15、その次のセッション）: 自分の会話の記録（`~/.claude/projects`、428 ファイル・3.7 GB の JSONL）を Soro で読んだ（§11.237）**。利用者の問い「あなたが使いたい道具になったか」に、使って答えるため。直したもの: MCP の答えが列の名前・格子で 22〜88 万字（列は 40 まで）、空の `.jsonl` 1 つで表が 0 行・SR223 が 428 回（空は 0 行、失敗は 1 回）、**キーが id やパスの辞書で 24 万列・作った CSV 200 GB・25 分で終わらず**（数え方で辞書を見分け 1 列に: 489 列・3.9 GB・35 秒）。全テスト 1,709 件。e2e・`Check-Xlsx`・ランダム編集は回していない（JSON の読み方と答えの文だけ）。続けて §11.238: `soro_inspectFile` が種類の混ざった JSONL を `type` ごとに言い（各種類の自分の列）、1% 未満の行しか埋めない列は名前だけ、`col` の行だけ違う JSON のファイルは同じ種類。全テスト 1,710 件。続けて **§11.239（前からの不具合）: JSON の行の場所がずれていた**（セルの改行・空行の分。`:102` と言った行が 53 行目）→ 作った CSV の隣にファイルの行の対応を書く。**§11.240 `each 列`**: 配列の要素ごとに 1 行（読むときに CSV へ広げる: 増分の作りに触らない）。`where` のある表で `each` が抜けていた（`Reading` の写し）のは実物で見つけて直した。全テスト 1,712 件。e2e・`Check-Xlsx`・ランダム編集は回していない（読み方と場所だけ。VSIX の色付けは作り直しが要る）。MCP サーバーを作り直して入れ直すまで、AI には古い inspect と手引き。
  - 確かめた本: スクラッチの `all/all.soro`（`folder "%USERPROFILE%/.claude/projects"`, `from "*/*.jsonl"`, `where type = "assistant"`）。
- **同じ日の続き（2026-12-15、その次のセッション）: 日付・日時・月の上の線・面・点を時の場所に（§11.241）**。roadmap の残りに、借金の無い図の仕事（A3 の残りの誤差棒・対数の軸、A4 ヒストグラム）があり、その前に「黙って誤る図」の残り（抜けた日が詰まって見える）を片付けた。`Chart.Time`、`Workbook.TimePlace`、`ChartPicture.TimeTicks` と grid.js の `timeTicks`（同じ刻み）。`ChartTimeTests` 13 件。絵は PNG で、プレビューは試験台で見た（**試験台で図を見るやり方**: `$env:SORO_CHART_OUT` に `editors/vscode/test/data` を入れて `ChartTimeTests.The_book_for_the_preview` を回すと `dates-book.json` ができる → `node test/serve.js 8765` → `book-harness.html?book=data/dates-book.json` → 図のタブ。終わったら JSON を消す）。**合わせて直した前からのこと**: §11.240 の手引きの行で `write` が 64,176 字になり、上限 64,000 字のテストが落ちていた（行を縮めた）。全テスト 1,724 件（直す前の 1 件の失敗を除き通った。直した後は該当のテストを回した）。e2e・`Check-Xlsx`・ランダム編集は回していない（図の描き方だけ。書き出しの式も増分の作りも触っていない）。**次の候補**: A4 ヒストグラム（`kind hist`・`bins`。`floor` が下ごしらえ）、A3 の残り（誤差棒、対数の軸）。
  - 続けて（同じセッション）: **ヒストグラム `kind hist`・`bins 幅`（roadmap の A4、§11.242）**。`Workbook.Histogram`、`Chart.Edges`・`EdgeNames`、絵とプレビューは棒が隙間なく並び、区間の端の数が棒の間に、縦の目盛りは 1 未満に刻まない（`TicksOver` の `whole`）。補完・色付け（`bins`）・種類のボタンのアイコンと「ヒストグラム」の言葉。手引き: `write` の 6 章に 1 行、`tasks` の計測とログ（所要時間）に 1 文ずつ。`write` が 64,000 字を越えるので、色とスタイルの段落を縮め、日付の線の文を §11.241 に合わせた。`ChartHistTests` 10 件、補完の順のテスト 2 件を直した。全テスト 1,735 件・e2e 48 項目が通った（e2e の種類の順の手順に `hist` を足した）。絵は PNG で、プレビューは試験台で見た（`ChartHistTests.The_book_for_the_preview` が `hist-book.json` を書く）。**e2e は必ず `-Build` を付ける**: 付けないと `editors/vscode/server`（2026-12-13 の古い同梱サーバー）で走り、ページの絵の手順が落ちる（絵を描けない古いサーバー）。`Check-Xlsx`・ランダム編集は回していない（書き出しの式も増分の作りも触っていない。図は Excel へは数の表で書くだけ）。**次の候補**: A3 の残り（誤差棒 `error 列`、対数の軸）。VSIX を作り直すまで、VS Code では新しい種類のボタンと色付けは見えない。MCP サーバーを作り直して入れ直すまで、AI には古い手引き。
  - 続けて（2026-12-16、同じセッション）: **誤差棒 `error 列, …` と対数の軸 `xlog`・`ylog`（roadmap の A3 の残り、§11.243）**。`Chart.Errors`・`XLog`・`YLog`、`ChartPicture.LogTicks` と grid.js の `logTicks`、対数の軸の上の fit の線は 49 点に刻んだ曲線。0 以下は描かず警告。`ChartErrorLogTests` 14 件（試験台用の本を書く 1 件を含む）、補完の順のテスト 1 件を直した。全テスト 1,749 件・e2e 48 項目が通った。絵は PNG で、プレビューは試験台で見た。**手引き `write` は 64,000 字の上限の際**（この回で 2 度越え、括弧書きを縮めた）: 次に `write` に足すときは、先に何かを `write:logs` へ移すか、上限の意味（1 回の答えに収まるか）を測り直す。**grid.js の注意**: `Update-MatchInFile` の置き換えが、横棒の `drawAcross` の同じ形の行にも当たる（`const all = …`、ツールチップの行）。この回 2 度当たり、戻した: grid.js では置き換え前に `-Contains` で数を見る。roadmap の A 系で残るのは A2（誤差の伝播、利用者か試用が求めたら）と docx・LaTeX。図の残りの気づき: 誤差棒は縦だけ（横の誤差 `xerror` は作っていない）、`barh` の誤差棒も無い。
- **2026-12-16、次のセッション: 群の中の順位 `rank` と、最後の N 行の集計 `last N`（roadmap の C3・C1、§11.244）**。Lab の `feedback/open/` は F0018（利用者の Slack の確認待ち）だけ、roadmap の順位の項目は済み・利用者の判断待ち・Lab の仕事だけだったので、「求められたら」と置いていた C の中から、借金の無いものとして取った。`rank(by 部門 sort 金額 desc)`（同じ値は同じ順位、空は空、ピボットでも。Excel へは式）、`avg(売上 by 科目 sort 月 last 3)`（N 行に満たない所は空。Excel へは値）。窓の見分けは `CallExpr.IsWindow` と `BookParser.WindowAt` の 1 か所ずつに寄せた。`RankAndLastTests` 6 件、文面・補完の順のテスト 4 件を直した。**ランダム編集 146 で前からの食い違いを見つけて直した（§11.245）**: 1 度だけ計算する集計（列全体・`first(TABLE …)`・群の行）の誤りを、2 回目からの行で「伝わった誤り」にしていたので、所見が名指す行が計算の順で変わった。覚えた答えをそのまま返す（窓は前からこう）。**答えが変わる本**: そうした誤りの所見が「[row X]」から「[N rows, first X]」に。直した後の全テスト 1,755 件が通り、ランダム編集 146〜151（6 回 × 24 手、450 回、34 分）は全部一致。**次は 152 から**。`ScalingProbeTests` の `rank`（3.2 倍）・`last N`（4.9 倍）は行に比例（Release、静かな窓ではない）。**注意**: ランダム編集の途中で、別の作業ツリーで別の回を走らせると、一時フォルダ（`%TEMP%\soro-tests`）を消し合って偽の食い違いが出る（この回で 6 冊が止まった）。`Check-Xlsx`: `samples/orders`（188 個）・`samples/budget`（16 個）・試しの本（21 個）が一致。手引き `write` は再び上限を越え、`shape` の細目を 3.2（`write:logs`）へ移して収めた。**続けて（同じセッション）: C2 の刻みの丸め（§11.246）**: `ceil(x, 刻み)`（`floor` の対）と `round(x, 刻み)`（刻みは単位つきの数か時間の長さ、単位の無い数は今までどおり桁）。roadmap の `to` の形は採らなかった（`floor(x, 刻み)` と書き方が割れる）。`round(金額, -2)` は断って刻みを言う。Excel は試しの本で 40 個が一致。SR320 が無い `ceiling(…)` を勧めていたのを直した。ランダム編集は回していない（スカラーの関数だけで、増分の作りは触っていない）。**続けて: C4 の営業日（§11.247）**: `workday`・`workdays`・`isWorkday` と、本の左端の `holidays 表`・`weekend sat, sun`（暦は本に 1 つ、祝日は推測しない）。暦は事実 `FactKey.Calendar` としてセルに記録。Excel は WORKDAY・NETWORKDAYS（週末が土日でなければ `_xlfn.….INTL`）で、試しの本 2 冊と見本 `samples/schedule`（新しい見本）が一致。**これで roadmap の C1〜C4 は済み**（B3 `compare`、A2 の誤差の伝播、docx、LaTeX、D2 ブラウザは残る）。**気づき（追っていない）**: ファイルの表の列は、暦の記録を外しても左端の行の書き換えで計算し直されていた（チャンク単位の使い回しの道。本の中の表では記録が要ることをテストで見た）。全テスト 1,766 件が通り、ランダム編集 152〜157（468 回、24 分）は全部一致。**次は 158 から**。**締めの前に確かめた（2026-12-16）**: `npm run build` と `npm run unit`（14 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った。色付けの文法は node で正規表現を組み、`rank(`・`ceil(`・`workday(`・`workdays(`・`isWorkday(` と左端の `holidays`・`weekend` に当たることを見た（画面では見ていない）。VSIX は `tools/Package-And-Install.ps1 -NoInstall` で `editors/vscode/soro.vsix` に作った（入れるのは利用者）。VSIX の色付け（`rank`）は作り直しが要る。MCP サーバーを作り直して入れ直すまで、AI には古い手引き。

- **2026-12-16、その次のセッション: 表の突き合わせ `compare`（roadmap の B3、§11.248）**。Lab の `feedback/open/` は F0018（利用者の Slack の確認待ち）だけのままだったので、roadmap の残り（B3 `compare`、A2 の誤差の伝播、docx、LaTeX、D2 ブラウザ）から、借金の無い B3 を取った。`compare 照合 from 請求 with 入金 on 請求番号` が、2 つの表の行を **1 対 1** で並べ（同じ値の行は順に 1 つずつ。余りと相手のいない行は片方だけの行）、列 `state`（`same`・`differs`・`only in 請求`・`only in 入金`）と `differs`（合わない列の名前）で合い方を言う。両方に同じ名前である列を全部比べ、`except 列` で外し、`same 金額 = 入金額 within 1円` で名前の違う列と幅を言う。**compare は本の check**（内訳を言う: `2 the same, 2 differ (顧客 1, 金額 1), 3 only in 請求`）。`where` は並べる行を絞るだけで、内訳と check は全部の組について言う。片方だけの行の `入金額 - 金額` は空。
  - **作り**: 新しい種類の表は無い。「1 つ目の表から作る表＋種類 `compare` の `join`」で、行の組は `Workbook.Joined` の枝 1 つ、2 つの列は間の表の計算列（中だけの関数 `compared()`・`differing()`、check は `agree(表)`。`Workbook.Compare.cs`、`TableData.Compared`）。列の組はビルド時に決まる（ファイルの見出しを読むまで分からない）ので、`pair` のように本を読むときの読み替えにはしていない。
  - **確かめたこと**: `CompareTests` 8 件（増分と開き直しの突き合わせ 8 手を含む）、補完 8 か所、全テスト 1,788 件（この機械で全部通った）、`npm run build`・`npm run unit`（14 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った、色付けの文法は正規表現を組んで compare の頭の行と `except`・`same` に当たることを見た（画面では見ていない）、`ScalingProbeTests` に compare の 2 行を足した（**回していない**: 静かな窓で）、`Check-Xlsx` は見本 `samples/reconcile`（新しい見本）の 38 個が一致・修復なし（compare の下の計算列は値で書く: 片方だけの行の差を Excel が数にするのを、これで見つけた）、MCP の `soro-dev` で本を書いた、`soro explain` は合わない 2 つの値を言う（行は場所で名指す: `照合["invoices.csv:5"].differs`。compare にキーは無い）。
  - **手引き**: `write` に 3.10。**上限のため 3.6 Marks を `write:logs` へ移した**（`BookTools.OfLogs`）。`tasks:budget` に 6（突き合わせの手順）。
  - **見ていないもの**: VS Code の画面（プレビューの compare のタブ、補完、色付け: VSIX の作り直しが要る）、プレビューで compare のセルを打つこと（`join` の表と同じ道のはず。試していない）、大きな表（100 万行）の速さ、`use` で取り込んだ本の compare。MCP サーバーを作り直して入れ直すまで、AI には `compare` も新しい手引きも見えない。
  - **ランダム編集の 160 番で見つけた前からの遅さ（直していない）**: 合成の本（many rows）の `disk` の回、手順 21「items.csv の列 `at` を `at2` に改名」で、開き直した本の計算が終わらない（8 分待って止めた。食い違いではなく遅さ）。スタックは `AllCells → Aggregate → KeptWhere → Scalar → AfterOrBefore → PlaceName / RowPlace / PlaceLine`（場所の正規表現 `PlaceSaid`）: 時刻の列が無くなったあとの `after at` が、行ごとに 1 行ずつ探す道（`AfterOrBefore`）に落ち、行 × 行で場所を引いている、と読める（確かめたのはスタックと手順まで。式は特定していない）。compare の経路ではない（合成の本に compare は無い）。**再現**: `$env:SORO_FUZZ='1'; $env:SORO_FUZZ_STEPS='24'; $env:SORO_FUZZ_FROM='160'; $env:SORO_FUZZ_TRACE='1'; $env:SORO_FUZZ_LOG=…` で `dotnet test Soro.Tests --filter "FullyQualifiedName~RandomEditTests&DisplayName~many"`（`SORO_FUZZ_TRACE` は、手順を始める前にも 1 行書くようにした: 終わらない手順が何かが分かる）。**次に見ること**: 列の名前が引けなくなった `after`・`before` が速い道（`KeptInTime`）に乗らない訳と、乗せられないなら断ること。利用者の本でも、時刻の列の名前を変えた瞬間に固まりうる（LSP は 10 秒で見捨てる: §11.216。MCP と CLI は待ち続ける）。160 番を飛ばして 161〜166 を回した: 81 件 × 6 回 × 24 手 = 486 回が全部一致（22 分。見本 `samples/reconcile` の 3 通りを含む）。158・159 は 160 で止める前に通った本だけ（全部ではない）。**次は 167 から**。
  - **気づき（決めていないもの）**: (1) compare の行にキーが無いので `soro_editRows` や `照合["INV-1004"]` で行を名指せない（場所か `first(照合 where …)`）。`on` の列が両方でキーのときだけキーにする案はある。(2) Excel へは check を結果で書く（`where` の下で数え直すと合わないため）。(3) `soro_inspectFile` は、似た 2 つのファイルに compare を勧めない。試用で要ると分かってから。

- **2026-12-16、その次のセッション: 160 番の遅さ（§11.249、`5a3be6f`）と、赤かった CI（§11.250）**。
  - **§11.249**: 上の「160 番で見つけた前からの遅さ」は直した。表に列 `at` が無いと `after at` の `at` は尋ねる行の場所になり、場所の時は速い道（`KeptInTime`）に乗らず行 × 行だった（6,000 行で 177 秒 → 0.5 秒）。場所から行を引く `RowAt` も表ごとの索引（`Workbook.Placed`）に。160 番は 3 通りとも一致、手順 21 は 2 秒。ランダム編集 158〜160（243 回）と 167〜172（486 回、26 分）は全部一致（158〜160 の途中で、私が同時に別のテストを回して偽の食い違いを 1 件出した: schedule の 159 番。その本だけ回し直して一致）。**次は 173 から**。
  - **§11.250（利用者:「プッシュしたら CI が赤になったので、これも順に見て」）**: CI は 2026-12-14 の push から赤だった。訳は 5 種類: (1) **CI は .NET 11 の上で走り（`RollForward=LatestMajor`）、11 は double→decimal を 15 桁に丸めない** → 製品の `sqrt`・`stdev` などの答えが変わっていた。`Workbook.OfDouble` に寄せた。(2) **`SORO_MCP_RECORD` の記録が Linux・macOS で行を失う**（`FileShare.Read` は排他でない）→ Windows 以外は `FileShare.None`。(3) CI の Linux の Edge が印刷できない → 見つけたブラウザを順に試す（`PageHtml.Browsers`）。(4) UTC の機械での `zone local` のテスト、(5) `(decimal)n` の期待値: テストを直した。手元の全テスト 1,798 件、`Check-Xlsx` 見本 22 冊が一致。**(1)〜(3) は手元では確かめられない（.NET 11・Linux・macOS が無い）: 利用者が push した後の CI を `gh run list` で見て、赤なら続きを直す**。(3) は、Chrome も印刷できなければまだ赤い（そのときは誤りの全文が CI のログに出るようにしてある）。
  - **その後、利用者が push し、CI は緑になった**（2026-12-16、`2ba6f98`。3 つの OS とも）: (1)〜(3) は CI の上で確かめられた。
  - **ページを Word 文書に（roadmap の A5 の残り、§11.251）**: 利用者に作り方を見せて「良い」。出力先が `.docx` なら Word 文書（`soro_export`、`soro export … --tab`、プレビューの Export、`soro/exportTab` の `as: "docx"`）。`Soro.Core/Tools/PageDocx.cs` の 1 ファイル、**依存は足していない**（zip と XML を手で書く。Markdig の木をたどる）。全テスト 1,802 件、e2e 全部通った（docx の 1 手を足した）、`npm run unit` も通った。**実物の Word 16 で開いて、Word が印刷した PDF を目で見た**（`tools/Check-Docx.ps1 BOOK.soro PAGE -Pdf`: 新しい道具）。**見ていないもの**: Word 以外（LibreOffice、Google ドキュメント、Mac の Word）、VS Code の Export のメニューを画面で、VSIX の作り直し。MCP サーバーを作り直して入れ直すまで、AI には `.docx` も新しい手引きも見えない。手引き `write` は 1 行だけ直した（上限のテストは通った）。
  - **道具の注意**: `dotnet test Soro.Tests` は `Soro.Cli` を作り直さない。CLI で確かめる前（`Check-Xlsx`・`Check-Docx`）は `dotnet build Soro.slnx`（古い CLI で docx を見て、直したはずの不具合を 1 度見直した）。`readonly record struct X(int A = -1)` の `new X()`・`default` は既定値を使わず 0。
  - **次の候補**: A2（誤差の伝播）は `NumberValue` に触るので、先に利用者に聞く。D2（ブラウザ）はまず設計。LaTeX の書き出しは順位が低い。`ScalingProbeTests` の compare の 2 行は静かな窓で。Lab の roadmap の A5 の状態は書き換えていない（Soro-Lab のセッションの仕事）。

- **2026-12-16、その次のセッション: 0.3.0 を出す用意**（利用者:「v0.3.0 をリリース可能な状態かな」）。`CHANGELOG.md` のいちばん上の節を `## 0.2.1` から `## 0.3.0` に（この文書の上のほうの「CHANGELOG の 0.2.1」は、その節のこと）。README と拡張の README の「Not there yet」の古い文（ヒストグラムと散布図が無い、単位は換算しない）を直した。CI は `1d54bf1`（docx）で 3 つの OS とも緑。**タグの後に見ること**: Release の workflow で Marketplace への公開が通るか（`-p` を外して初めての公開。`VSCE_PAT` の期限は確かめていない）、成果物に `Markdig.dll` と SkiaSharp のネイティブが入り `libSkiaSharp.pdb` が入っていないこと。出たら、入れてある 0.2.0 の拡張を入れ替えた後に `%TEMP%\soro-lsp-shadow` を消す。
  - **0.3.0 を出した**（2026-12-16、利用者がタグを打って push した。タグは `277991f`）。確かめた: CI と Release の workflow は成功（Release は 17 分）、GitHub Release `v0.3.0` に 14 個（VSIX 8 つ、zip・tar.gz 6 つ。VSIX は 51〜56 MB）。Marketplace に 0.3.0 が 8 つのプラットフォームで出ている（`npx vsce show yotsuda.soro --json`。`-p` を外した公開が通った）。成果物の中身は `soro-win32-x64-0.3.0.vsix` で見た: `server/Markdig.dll`・`SkiaSharp.dll`・`libSkiaSharp.dll`（12.7 MB）があり、`libSkiaSharp.pdb` は無い（pdb は自前の 4 つ、計 0.7 MB）、`package.json` の版は 0.3.0。**確かめていない**: ほかのプラットフォームの成果物の中身、配布の形で絵が描けること（入れて動かしてはいない）、macOS・Linux の字の見た目。**この下の 3 つ（r47、★、r48）は 0.3.0 の後のコミットで、`CHANGELOG.md` の `## 0.3.1` の節にある**（版の番号は仮。`mark where` で読めなくなる本があるので、0.4.0 にするかは利用者が決める）。0.3.0 には、フォルダ外のデータの `soro_inspectFile` が error で返る不具合が入っている（0.3.1 で直る）。
  - **続けて: 47 回目の試用（Lab の `trials/r47_20261216-1204`、DESIGN §11.252）**。利用者がフォルダを示した。`tasks:logs` だけの回で、指摘 7 つを実物のログ（`F:\tmp\Logs`）で試してから決めた。**入れた**: 外れた余白の `count(…) = 0`（和も）の SR401 が最初の行を言う（`; the first at Robot.log:75117 (Application is shutting down...)`。`all(…)` も同じ書き方）、後ろの言葉で長さと分かる日数（`6 日以上`・`3 日後`）を SR270 に。**文法は変えなかった**: `'…'` の文字（2 回目。書き方が 2 通り）、`mark where 条件`（同じ）、`during` に行の集まり（pair の列で数えて `sum` で書ける。初めての要望。次に求められたら、`runs` のピボットの行を `during` に渡す形から考える: §11.252 の 4）、下書きの `{_}`。**手引き `tasks:logs` に足した**: `"` は 2 つ書く（載っていなかったのが断りの原因）、`last(studio before 再開)`、`during` は 1 行、見出しにも `{{ }}`。Lab の `trials/README.md` に r47 の行を足した（Lab の commit は利用者か Lab のセッション: こちらでは commit していない）。`FortySeventhTimeTests` 3 件。ランダム編集は回していない（増分の作りは触っていない: check の中で `first` を 1 度尋ねるだけ）。MCP サーバーを作り直して入れ直すまで、AI には古い手引き。
  - **続けて: プレビューの ★ を押すと、印を付けた本の行へ（利用者の依頼、DESIGN §11.253）**。`Workbook.MarksNaming`、行の答えの `markBy.line`、grid.js の `markLook`。試験台 `test/grid-harness.html?book=orders&marks`（`marks` を足した: 2 行目が名前つきの印）を Chrome で開き、★ を実際に押して `reveal` が送られることを見た。**実物の VS Code の画面では見ていない**（VSIX の作り直しが要る）。**試験台の座標の注意**: `getBoundingClientRect` の値は、スクリーンショットの座標と合わなかった（グリッドの拡大のぶん）。押す場所は zoom した絵から取る。
  - **続けて: 48 回目の試用（Lab の `trials/r48_20261216`、DESIGN §11.254）と、利用者の新しい方針**。**方針（2026-12-16 利用者）: 手元の既存の .soro の移行はコストに数えない**。良い形なら今の形を消して置き換え、見本・手引き・テストを一緒に直す（「書き方が 2 通り」は今も見送る理由、「既存の本が読めなくなる」は理由でない）。これで r47 の `mark where 条件` を入れ直した（`mark 条件` は断る）。r48 で入れたもの: **SR275**（`count(T where … 名前)` の名前が、pair・ピボットが T に足した隠れた列に読まれ、尋ねる側にも同じ名前がある: 警告。外の行は `稼働.開始` と書ける）、**`during` がピボットの行を取る**（元の行の最初から最後まで、両端を含む）、**SR264 が最初の行を言う**、**`soro_proposeBook` の `draft: true`**（断られた本文を 10 分覚え、edits を当てる）、**`tasks:logs` を 2 つに**（`tasks:logs2`）、**不具合: フォルダ外のデータの `soro_inspectFile` が error で返っていた**（`BookTools.Outside` が印を付けていた。0.2.0 の後の §11.218 から）。全テスト 1,810 件。
    - ~~残り: pair・ピボットが元の表に足す列を、名前の解決から外す~~ **入れた（同じセッション、DESIGN §11.255）**。元の表に足す列は `ジョブ_開始`・`日別_日` という書かれない名前（`ColDecl.As`・`For`、`BookParser.Made`）で、pair の表だけがそれを `開始` と見せる（`Column.There`）。pair の `where`・`sort` とピボットの `where`・窓の鍵は読み替える（`BookParser.Renamed`）。ピボットは `_madeFor` で引く。**SR275 は消した**。変わること: 元の表の行の上で pair・ピボットの列をほかから言っていた本は「名前が無い」（`count(実行 where 開始 != empty)` → `count(ジョブ)`）、Excel の元の表のシートの見出しが `ジョブ_開始` に。全テスト 1,811 件、e2e 全部通った、`Check-Xlsx` は見本 22 冊・14,745 個が一致、ランダム編集 173〜178（81 件 × 6 回 × 24 手、26 分）は全部一致。**次は 179 から**。
      - **その push の CI が Linux だけ赤（2026-12-16）**: `LspTests.What_is_wrong_in_a_csv_file_is_shown_on_its_cells` の 1 件。CSV の診断を「その URI の最初の知らせ」で見ていて、ファイルだけの所見（SR150）が本の所見（SR320）より先に届くと落ちる。SR320 を持つ知らせまで待つように直した（Windows・macOS は通っていた。製品の変更は無い）。サーバーが 2 度送ることはコードでは確かめていない: 落ち方（SR150 はあり SR320 が無い）からの見立て。次の push の CI で見る。
      - **pair・ピボットの作りを触るときの注意**: 元の表の列を名前で探すときは、書かれた名前でなく `ColDecl.As`（`c.Decl?.As == 名前`）か `Workbook.InSource(pivot, 名前)`。`where` のある表は「読む表」（`Reads`）が別の `TableDecl` を持つので、`t.Decl.ForPivots` は空のことがある: 作った側は列の宣言の `For` で見る（この回、`_madeFor` が入らずピボットが作れなかった: `InTimeTests`）。列の一覧を人や AI に見せる所は `TableData.Sayable`。
  - **続けて: 49 回目の試用（Lab の `trials/r49_20261216`、DESIGN §11.256）**。§11.255 までの MCP サーバーの最初の回（断り 0）。入れたもの: `(T where C).列.date`（不具合）、**SR275**（中身のない主張: `count(T where C after M) = 0` で M が `last(T where C)`）、**SR276**（「次の 2 つ」と箇条の数）、名前なしの `rows 版, runs(…)`、下書きの表の名前（`helm`）。全テスト 1,815 件。e2e・`Check-Xlsx`・ランダム編集は回していない（式の読み方 1 か所、所見 2 つ、パーサーの `rows` の枝、下書きの名前）。
    - **利用者の方針（同じ日に重ねて）: コードを直す手間と既存の .soro の移行はコストに数えない。目指すのは使い勝手・処理速度・コードの質**。応急（所見で言う、手引きで案内する）で済ませず、根本を直す。
    - ~~次の仕事: 尋ねる行の列を `this.列` と書き、条件の中の裸の名前の「外側への黙った読み替え」をやめる~~ **作った（次のセッション、DESIGN §11.257。下の「2026-12-16、その次のセッション: `this.列`」）**。以下は作る前の記録。作るときに見る所: `Workbook.Eval.cs` の `EvalPath`（列を `ctx` から外へ順に探す輪: 集計の中の `ctx.Inner` を越えて外へ出るのをやめる）、`OfItsRows`・`KeptInTime`・`MatchedBy`（条件が尋ねる行を読むかの見分け）、`ExcelFormula` の `Scope.Outer`、`after`・`before`・`during`・`around` の後ろと `by`（今のまま、尋ねる行について言う）、`Workbook.UnknownNames`（問いの名前の確かめ）、手引きの `first(話題表 where 入力 has 語)`。ランダム編集の深い回（**次は 179 から**）と `ScalingProbeTests`（静かな窓）を一緒に。
    - **回していないもの**: ランダム編集（`during` のピボットの枝は区間を覚えず、尋ねるたびにピボットの行の `min`・`max` を尋ねる: 単位の記録はそれに任せた。`ScalingProbeTests` に `during ピボットの行` の 1 行を足して、静かな窓で見る）、e2e（★ の後は回した。その後の変更は核と MCP）、`Check-Xlsx`（書き出しの式は触っていない）。VS Code の色付けは `mark where` のままで困らないはず（`where` は前から語）だが、画面では見ていない。
    - 作らなかったもの: 幅のある mark（2 回目。3 回目で作る）、`@印`、`^開始`・`this.`（表の名前を付ければ書ける）、`during A .. B`、同じ集計を 2 度書いたときの info。

- **2026-12-16、その次のセッション: `this.列`（DESIGN §11.257、`872f40f` と続きのコミット）**。§11.256 の終わりの案を、そのとおりに作った。
  - **決まり**: 集計が行ごとに読むもの（数える式と `where`）の中で、裸の名前は「読んでいる行の列」か「本の名前（値・印・表）」だけ。尋ねる行（式が立っている行）の列は `this.列`（`count(実行 where timeStamp < this.開始)`、同じ表の中の `sum(金額 where 月 <= this.月)`）。読んでいる行に無い裸の名前は SR201 で断り、`this.列` を言う。`after`・`before`・`during`・`around` の後ろと `by` は今までどおり（`this.` を書かない）。`this` は 1 つ外だけ、2 つ外は `表.列`。集計の外と、窓（`cumsum`・`prev`・`next`・`rank`・`last N`）の中の `this.` は断る。
  - **作り**: `EvalPath` の列の輪はその行の表だけ、`this.` は `OfAsking`（`ctx.Outer`）。速い道の見分け（`OfItsRows`・`OfAsker`）は式の形で決まり、尋ねる側の値は `ctx.Inner(t, -1)` で読む。`Workbook.Names` は `this.開始` を `開始` と数える（依存・`mask`・輪郭読みで要る列）。`SaysThis`・`ReadsAsking`（ピボットの小計の道、問いの「1 度だけ」、窓の断り）。Excel（`ExcelFormula` の `Scope.Outer`）、補完（`this.` の後ろ、候補の最後に `this`）、色付け（`this` の点の前）。
  - **触るときの注意**: (1) 集計の `where`・数える式を、尋ねる行の文脈なしで（`new Ctx(t, row, null, …)` や尋ねる側の `ctx` そのままで）読む道を足すときは、先に `ReadsAsking(call)`／`SaysThis(where)` で `this.` を除く（除かないと「集計の外の this」の誤りになるか、最初に尋ねた行の答えを全部の行に配る）。(2) 答えを覚える道（`OfGroup`・`_rowsOf`・`_keptInTime`・窓）は `OfItsRows` が真のときだけ: `this.` を読む式は `OfItsRows` が偽になるので、新しい覚えもこの見分けを通す。(3) 名前を式から集めるときは `Names`（`this.x` は `x`）。頭の名前を自分で取る所（`Segs[0]`）は `This` を先に見る。
  - **変わること**: 尋ねる行の列を裸で読んでいた式は SR201（書き方つき）。本の値と尋ねる行の列が同じ名前のとき、裸の名前は値になる（前は列）。見本（`samples/`）に当たる式は無かった（`soro check "samples/**/*.soro"` で見た）。Soro-Lab の `trials/` の古い本には当たるものがある（記録なので直さない）。Lab の `kits/` の文に古い書き方があれば Lab のセッションが直す。
  - **確かめたこと**: 全テスト 1,821 件（`ThisRowTests` 3 件、`EditsOfEachKindTests` の 1 件 × 3 通り、補完のテスト）。ランダム編集 179〜184（81 件 × 6 回 × 24 手 = 486 回、26 分）は全部一致。**次は 185 から**（走らせたのは `872f40f`。その後に足したのは窓の中の `this.` の断りだけで、増分の作りには触っていない）。`Check-Xlsx` は見本 22 冊が全部一致（`trends` の 13,976 個ほか）と、試しの本（`sum(金額 where 月 <= this.月)` ほか 8 個）。e2e（`-Build`）は全部通った、`npm run build`・`npm run unit`（14 件）。MCP は `soro-dev` で、断りの文面、`first(価格表 where 下限 <= this.数量 sort 下限 desc).単価`、問いの `col 以上 = count(where 数量 >= this.数量)` を見た。`ScalingProbeTests` の `this.` と「尋ねる行」の 13 行は行に比例（Release、**静かな窓ではない**: 4,000→16,000 行で 1.0〜8.1 倍、16,000→64,000 行で測り直した 4 行は 3.2〜4.8 倍）。
  - **見ていないもの**: VS Code の画面（`this.` の補完の窓、色: VSIX の作り直しが要る。文法の正規表現は node で当たることを見た）、`ScalingProbeTests` の全体を静かな窓で（compare の 2 行、`during ピボットの行` も前からの宿題）。MCP サーバーを作り直して入れ直すまで、AI には古い手引き（裸の名前の書き方）が見える: **入れ直す前の版は裸の名前を読み、入れ直した後は断る**。CI は `36774ad` の push が Linux で赤のまま（直しは `d307389`、未 push）: 次の push の後に `gh run list` で見る。
  - ~~**気づき（直していない）**: Excel への書き出しで、`first(表 where … sort …)` の列が値になる理由の文が「the name '下限' is not known」~~ もう起きない（2026-12-20 に見た: §11.351 の回の HANDOFF）。
  - **次の候補**: 新しい試用（r50）で `this.` が手引きどおりに書かれるか（Soro-Lab のセッション）。A2（誤差の伝播）は `NumberValue` に触るので先に利用者に聞く。D2（ブラウザ）はまず設計。幅のある mark は 3 回目の要望で作る。Lab の `feedback/open/` は F0018（利用者の Slack の確認待ち）だけ。
  - **手引き**: `write` の 4 章（集計の文）に決まり、3.8 の `all`、4 章の 2 か所、`tasks` の表の 2 行（`this.入力`・`this.本文`）と「Within first(TABLE where …)」の段。**`write` は上限の際のまま**（この回は収まった）。
- **2026-12-16、その次のセッション: 50 回目の試用（Lab の `trials/r50_20261216`、DESIGN §11.258）**。利用者の方針が 3 度目に言われた（「実装コストと既存の .soro の移行コストは計上しない。使い勝手・処理速度・エレガントなソース」）ので、「書き方が 2 通り」で見送っていた 2 つを、古い形を消して置き換えた。
  - **入れたもの**: `changed(版 by 発信)`（読み替え。空のセルは変化でも相手でもない）、`largest(表 where …, 列)`・`smallest`（**`first(… sort 列 desc)` は断る**。`rank` の `desc` は残る）、**`{時刻:datetime}` が後ろのゾーンを読む**（空白 1 つを挟んでも。`UTC`・`GMT` も。**`{…:zone}` は断る**。`format` の「同じ名前は 1 度」に例外なし。`MadeFiles.Version` 6）、`exception`・`shape` がアセンブリを名前だけに、`exceptionType(文)`、**SR277**（「ない」と言う文の後ろの `= 0 show`。情報）、`edits` の `block: "page 所見 ## 2."`（ページの節）、`soro_query` の `width`。手引き: `spans` に空白を書ける（前から書けた）、`= empty` は `or` で落ちない、check は文が言うことを言う（`稼働[1]`）。
  - **読めなくなる本**: `first(… sort 列 desc)`、`{時刻:datetime} {時刻:zone}`、ゾーンを別の列に読んでいた `{時刻:datetime} {tz} […`（どの行も当たらず SR256。列を消せば読め、時刻にゾーンが付くので SR228 が出うる）。見本（`samples/`）に当たるものは無かった。
  - **確かめたこと**: 全テスト 1,829 件（`FiftiethTimeTests` 8 件）、`npm run build`・`npm run unit`（14 件）、e2e（`-Build`）は全部通った。`soro check "samples/**/*.soro"` は読めない本なし（「よく終わらなかった」5 冊は、見本が見せるための check の外れと、利用者の未追跡の本）。実物のログ（`F:\tmp\Logs`）で、r50 の本を新しい書き方で書き直して mcp-sitter の `soro-dev` で通した: `FileNotFoundException` の 24 件と 12 件が 36 件に、`changed` は 4 行、`during 稼働[1]` の check、節の `edits`、`width`。
  - **見ていないもの**: VS Code の色付け（`changed`・`largest`・`smallest`・`exceptionType`: VSIX の作り直しが要る。文法の正規表現に足しただけで、当たることは見ていない）、`shape` に足した 3 回の `Contains` の速さ（静かな窓で）、`Check-Xlsx`（書き出しの式は触っていない: `changed` は `prev` なので値、`largest` は `last … sort`）、ランダム編集（増分の作りは触っていない。**次は 185 から**のまま）。MCP サーバーを作り直して入れ直すまで、AI には古い手引き: **入れ直す前の版は `first(… sort 列 desc)` と `{時刻:zone}` を読み、入れ直した後は断る**。
  - **しなかったもの**: 印の 1 行だけを見る check への所見（文が何を言っているかは読めない）、問いの答えの「In the book, as a pivot:」を縮めること。
  - **気づき（決めていないもの）**: `soro_query` の `width` は MCP だけ（CLI の `soro query` には無い）。`largest` の列は名前だけ（式は書けない: `first`・`last` の `sort` と同じ）。


- **同じセッションの続き: 51 回目の試用（Lab の `trials/r51_20261216-1538`、DESIGN §11.259）**。§11.258 までの MCP サーバーの最初の回で、`largest`・`changed`・ゾーンなしの `format` が断りなく書かれた。
  - **入れたもの**: **`mark 名前 = 表 where 条件`**（行の集まりに名前。`TableDecl.OfMark`: 表から作る表で、元の表で ★、プレビューのタブは無い。`count(切断)`・`first(切断).at`・`{{ 切断 }}`。「幅のある mark」の 4 回目の要望）、**三値の `or`・`and`**（空のセルで言えない側は、もう一方が決める。`EvalBinary` の頭）、**SR278**（同じ行を 2 つの列が尋ねる）、**SR279**（印の式に手で書いた時刻）。手引き: `or` の段を書き直し、check の節の `稼働[1]` を `first(稼働 where 終了 = 途絶.前)` に、行の集まりの印。
  - **答えが変わる本**: 空のセルのある列を `or` の左に書いていた条件（もう一方が真の行が入る）。
  - ~~作っていないもの（次に作る）: `at 時`~~ **作った（次のセッション、§11.260。下の「2026-12-16、その次のセッション: `at 時`」）**。
  - **確かめたこと**: 全テスト（`FiftyFirstTimeTests` 3 件）、e2e、実物のログで行の集まり・`first(稼働 where 終了 = 途絶.前)` の check・SR279（mcp-sitter の `soro-dev`）。**見ていないもの**: プレビューの画面（★ が行の集まりの行に付くこと、タブが増えないこと: モデルはテストで見た）、行の集まりの Excel のシート、`use` で取り込んだ本の行の集まり、行の集まりの条件の終わりの `after 印`（表の `where` と同じに読むはずだが試していない）、ランダム編集（**次は 185 から**。三値の `or` は読むセルが増えるだけで、増分の作りは触っていない）。
  - **手引きの長さ**（1.5 万トークン、英語が独特）は直していない: §11.259 の終わり。

- **2026-12-16、その次のセッション: `at 時`（DESIGN §11.260）**。§11.259 の終わりの案を作った。始めに見たこと: CI は緑（`1cbfbc0`。`ccb9f71`・`ccf35a8` は未 push だった）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い。
  - **決まり**: `at 時` は、その時に書かれた行があれば `during` になる行。対（対から作った表）は始まりから終わりまで（終わらなかった行は次が始まる直前まで）、ピボットは元の行の最初から最後まで、ほかの表はその時刻の行。`after`・`before`・`during` と同じ所に書く（集計の条件、表・ピボットの `where` の終わり、問い）。時は尋ねる行の所で読む（`first(ジョブ at 時刻)`: `this.` を書かない）。`within` は断る、場所（文字）は取らない。問いの `表 at FILE:LINE` は今までどおり丸ごとの行で、後ろが時なら条件（`WholeRowAsked`）。
  - **作り**: `Workbook.Eval.cs` の `At`・`MomentAt`・`Held`（行が占める時の唯一の定義）・`HeldRows`（表ごとに 1 度の索引: 始まりの順＋終わりの最大の木）・`KeptAt`（速い道。`FirstOrLast` と `KeptWhere` の頭）。`Lasting` の対の部分を `LastingOf` に分けた。パーサーは `InTime`・`AtInTime` と集計の輪、問いは `Workbook.Query.InTime` の語と `BeforeAName`、`SaysThis`、`OfItsRows`（`at` は偽）、`AsksTime`。
  - **見つけて直したこと**: 対の表への条件が「ファイルの表の上で同じ意味」（`OfFile`）と見なされ、`count(ジョブ at 時)` が対の行でなく始まりの行に聞いて 0 を返した → `OfFile` は `at` を言う条件を通さない（`SaysAt`）。**条件を別の表の行の上で読む道を足すときは `SaysAt` を見る**。
  - **ランダム編集の 190 番を調べる途中で見つけた遅さ（自分の変更のもの、直した）**: 190 番は合成の本の手順 6（items.csv に 5 行の塊を貼る）で計算が 60 秒の上限まで終わらなかった（その訳は次の項）。切り分けに CLI で `at` の列へ時刻でないセルを 1 つ入れると（列が文字になる）、5,000 行の本が 0.9 秒 → 3.1 秒になった。時が読めないと速い道が降り、`count(spans where kind = this.kind at at)` が、どの行も `kind` の合わない尋ね手のために対の行を全部なめた。時が読めないこと・表に時刻が無いことは行に依らないので、集計の頭で 1 度だけ確かめて誤りを返す（`WrongAt`。`FirstOrLast` と `KeptWhere` の入口）。~~`after`・`before`・`during` は同じ形にしていない: 時が読めないとき 1 行ずつ聞く道に落ちるのは同じで、条件の残りが尋ねる行を読むと行 × 行になりうる（§11.249 はその 1 つ）。次に揃える候補~~ **揃えた（§11.262: `WrongAt` は `WrongMoment` に）**。
  - **同じ 190 番で見つけた、前からの速い道すべての性質 → 直した（同じセッション、利用者「進めて」。DESIGN §11.261）**: 条件のうち行だけを読む部分が、どこかの行で誤りになると、速い道（`KeptInTime`・`KeptByMatch`・`KeptByOrder`・`KeptByAsker`・`KeptAt`）は降りて 1 行ずつ聞いていた（`price` に壊れたセル 5 つで、5,000 行の本の 1 手が 51 秒。スタックで確かめた: `KeptWhere → EvalBinary → At → Held`）。**決まり 1: `and`・`or` は誤りについても左右対称**（言えない側があれば、もう一方が決める。§11.259 の空のセルの決まりを誤り全般に。`EvalBinary` の頭）。**答えが変わる本**: 誤りのセルを読む部分を `and`・`or` の左に書いていた式で、右が決める行（誤り → 真偽。向きは誤りが減るだけ）。利用者に見せた案（「行だけを読む部分を先に読む」）とは違う形にした: そちらは答えが誤りに変わる本が出るので、採らなかった。**決まり 2: 速い道は誤りの行を選ばずに進み、誤りの行にだけ条件の全体を聞く**（`RestOn` が行ごとに 真・偽・誤り、`SomeFailed` の印、`FailedRows`、`FailedBefore`。`FirstOrLast` の `Picked` と `KeptWhere` の 6 行）。壊れたセル 5 つの本は 1.1 秒。**触るときの注意**: 速い道を足すときは、行だけを読む部分を `RestOn` で聞き、誤りがあれば `SomeFailed(where, t)` を呼ぶ。行を返した後は呼び出し側が `FailedBefore` を通す（`FirstOrLast` は `Picked`）。~~直していないもの: 尋ねる行と比べる列そのもののセルが誤りのとき（`price > this.least` の `price`）は、今も道を降りる。`after`・`before`・`during` の時が読めないときも同じ（上の項）~~ **次のセッションで直した（§11.262、下の項）**。スタックの取り方: `dotnet tool install dotnet-stack --tool-path <スクラッチ>` → 走っている `testhost` に `dotnet-stack report -p <pid>`。ランダム編集の合成の本の列は `count(items where dear at at)` のまま（この直しの見張り）。**確かめたこと**: 全テスト 1,841 件（`FailedConditionTests` 2 件を含む。左右対称にして落ちた既存のテストは無かった）、ランダム編集 193〜198（81 件 × 6 回 × 24 手 = 486 回、28 分）は全部一致、190 番の合成の本 3 通りも一致（1 回 10 分 → 30〜40 秒）。**次は 199 から**。**見ていないもの**: `Check-Xlsx`・e2e（回していない。誤りのセルのある本の数式は、Excel が `AND(誤り, FALSE)` を誤りにするので食い違う: 見本には無い）、`ScalingProbeTests`（誤りの無い条件の道は `_someFailed` の読み 1 回が増えただけ。静かな窓で全体を）、手引き（`and`・`or` と誤りのセルのことは書いていない: `write` は上限の際）。MCP サーバーを作り直して入れ直すまで、AI が使う版は前の読み方。
  - **確かめたこと**: 全テスト 1,839 件（`AtMomentTests` 7 件を含む。1 度目は手引き `write` が 64,024 字で 1 件落ち、行を縮めて通した）。`ScalingProbeTests` の `at` の 3 行は行に比例（Release、**静かな窓ではない**。16,000 → 64,000 行で対 2.5 倍・ピボット 4.0 倍・ふつうの表 4.9 倍、どれも 0.6 秒以下）。ランダム編集は、合成の本に `at` の列 4 つと対 `spans` を足した（**合成の本はその分長い**）: 185・186 番の合成の本 3 通りが一致。深い回 187〜192（81 件 × 6 回 × 24 手、55 分: 合成の本の 190 番が 1 回 10 分かかった。訳は上の 2 項）は全部一致。`WrongAt` を入れ、合成の本の列を替えた後、合成の本だけ 187〜192 を回し直して 18 回とも一致（10 分半）。**次は 193 から**。その後の全テスト 1,839 件も通った。CLI で書き方・断りの文面・Excel への書き出し（値で書き、訳を言う）、MCP の `soro-dev` で実物のログ（r51 の本）: `first(サービス稼働 at 途絶.前)` は `サービス稼働[1]` と同じ行、`uipath_studio col ジョブ開始 = first(execution_pair at 時刻).開始` も答える。
  - **見ていないもの**: `ScalingProbeTests` の全体を静かな窓で（`at` の 3 行、compare の 2 行、`during ピボットの行` が宿題のまま）、e2e（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない: `at` は値）、VS Code の画面（`at` は色付けも補完も足していない: `after`・`during` にも無い）。MCP サーバーを作り直して入れ直すまで、AI には `at` も新しい手引きも見えない。
  - **手引き**: `write` の 4 章の表に 1 行（**上限の際: 63,97x 字**。次に足すときは先に何かを `write:logs` へ）、`tasks`（問いの表に 1 行、「Which of them a time is in」の段、check の節の `first(稼働 at 途絶.前)`）。
  - **合わせて直した文面**: Excel への書き出しで、`after`・`before`・`during`・`around`・`at` を言う列が値になる訳を、その語で言う（`ExcelFormula` の頭の 1 行。前は、後ろの名前を先に読んで「the name 'at' is not known」とも言った）。**気づき（直していない）**: `at(x)` と関数の形で書いても条件として読む（`after(x)` も前からそう）。
  - **次の候補**: 新しい試用（r52）で `at` が手引きどおりに書かれるか（Soro-Lab のセッション）。A2（誤差の伝播）は `NumberValue` に触るので先に利用者に聞く。D2（ブラウザ）はまず設計。手引きの長さ（§11.259 の終わり）。Lab の `feedback/open/` は F0018（利用者の Slack の確認待ち）だけ。

- **2026-12-16、その次のセッション: 速い道の残り（DESIGN §11.262）と、その深い回で見つけた前からの 2 つ（§11.263・§11.264）**。始めに見たこと: CI は緑（`b68c8df`。`59c2b45` は未 push だった）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い。§11.260・§11.261 が「次に揃える候補」「直していないもの」と残したものを片付けた。
  - **§11.262**: (1) 読めない時は集計の頭で 1 度だけ言う。`WrongAt` を `WrongMoment` に広げ、`after`・`before`・`around`・`during` も同じ形に（時が時でない、場所に行が無い、`within` が長さでない、`during` が対の行でない、表に時刻が無い）。3 つあった写しを `MomentOf` の 1 つに。**答えが変わる本**: 時が読めないのに、ほかの条件で行が 1 つも届かず 0 と答えていた集計（誤りを言うようになる）。(2) 尋ねる行と比べる列そのもののセルが誤りでも道を降りない（`KeptByOrder`・`PlacedCells`・`Matching` の `asEqual`、`FailedRows` がその行も挙げる）。(3) 時で見つけた行に聞く部分が誤りでも降りない（`failedOn` → `FailedBefore` の `also`）。**合わせて見つけた前からの行 × 行**: `first(t where kind = this.kind and price > this.least)` が、尋ねる行ごとに見つけた行を並べ直していた（`FirstOrLast` の `End`。64,000 行で 7.5 秒 → 0.75 秒）。
  - **§11.263（前からの食い違い、ランダム編集の 201 番）**: 増分の計算が、表を作っている途中に列を先回りして全セル計算し（`Settled`）、まだ作られていない表（その列の表から作る対）を読む列が全行 SR215 になって残った。開き直した本は言わない。先回りは `NotMadeYet` で何も残さずにやめる（`NotAhead`）。**エディタで打っている利用者の本でも起きえた**（対から行を引く列 `first(ジョブ at 時刻).開始` を持つ本を編集すると、全行に SR215 が出て、開き直すと消える）。
  - **§11.264（前からの遅さ 2 つ、ランダム編集の 204 番）**: (1) `count(where jobId = this.jobId …)` を、jobId が空の行が尋ねると、全行を 1 行ずつ聞いていた（空の行の数 × 表の行）。`=` は空と空・空と `""` を等しいと読むので、列の索引に「何も持たない行」（`Blank`）を持たせて引く。4,000 行で 6.1 秒 → 0.1 秒。(2) 尋ねる側の値が誤りのとき（`kind = this.kind` で、その行の kind が誤り。204 番は型の表が消えて列ごと誤り）も各行に聞いていた: その部分はどの行でも誤りなので、それを除いた条件で行を見つけ（`PastAsker`・`Without`・`Found`）、最初の行に誤りを言わせる。4,000 行で 4.8 秒 → 0.07 秒。どちらも答えは変わらない。
  - **触るときの注意**（DESIGN の各節にも）: 時を言う条件を足すなら `WrongMoment` に 1 行。速い道が「誤り」で行を飛ばすなら、どの早い `return` よりも前に `SomeFailed`、`FailedRows` がその行を挙げること（多すぎてよい、少なすぎてはいけない）。値の順で見つけた行の最初・最後は `End`。`Settled` の下で例外が抜けうる所に途中の印（`Settling`・`Busy`・作りかけを入れた辞書）を置くなら `NotMadeYet` で戻す。`=` として行を引くなら `Matching(…, asEqual: true)`（空と `""` は等しい）、`by` として引くなら今までどおり（別）。
  - **確かめたこと**: 全テスト 1,846 件（`FailedConditionTests` に 4 件、`IncrementalBookTests` に 1 件: 守りを外すと落ちることを見た）。`ScalingProbeTests` に 7 行（CSV に、1 セルだけ数でない列 `odd` と、3 行に 2 行が空の列 `tag` を足した）: どれも行に比例（Release、**静かな窓ではない**。数字は DESIGN §11.262・§11.264 の表）。ランダム編集は、合成の本に 2 列（`dearer`・`nearOnes`）を足した（**合成の本はその分長い**）。深い回 199〜204（81 件 × 6 回 × 24 手 = 486 回、25 分）は、3 つを直した後で全部一致。**次は 205 から**。1 度目の 199〜204 は、201 番の食い違い（§11.263）と 204 番の遅さ（§11.264）で止めた: どちらも §11.262 より前のコードで同じに出ることを確かめた（`Workbook.Eval.cs` だけ戻して同じ番号を回した）。
  - **道具**: 走っている `testhost` のスタックは `dotnet tool install dotnet-stack --tool-path <スクラッチ>` → `dotnet-stack report -p <pid>`（204 番の遅さはこれで `KeptWhere` の 1 行ずつの輪と分かった）。ランダム編集の 1 つの回が何分も進まないときは、食い違いでなく遅さ: `SORO_FUZZ_TRACE=1` でどの手順かを見る（1 手の計算は 60 秒で打ち切られる）。直す前のコードと比べるには `git stash push Soro.Core/Workbook.Eval.cs` → 同じ番号を回す → `git stash pop`（テストは今のまま、核だけ戻る）。
  - **見ていないもの**: `ScalingProbeTests` の全体を静かな窓で（`at` の 3 行、compare の 2 行、`during ピボットの行` も前からの宿題）、e2e（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。手引きは変えていない（書き方は変わらない）。MCP サーバーを作り直して入れ直すまで、AI が使う版は前の読み方・前の速さ。
  - **同じセッションの続き（利用者:「残りのふたつをやって」。DESIGN §11.265）**: (1) **値も先回りで計算されていた（前からの食い違い、再現した）**: 「前の版が読んだものが同じか」を見る `Current` が、読んだものが値ならその場で値を作る。表を作る途中だと、対を数える値（`value spanned = count(spans)`）が SR215 になり、開き直した本は言わない。`Current` の全体を先回りとして扱う（`NotMadeYet` なら null =「同じでない」）。(2) **誤りの行が多い本の「誤りの行の数 × 尋ねる行」**: 誤りの行を「どの部分が除かれるか」で組に分け（`FailedOf`・`FailedGroup`）、残りの条件で表全体から行を見つけて、組の行であるものだけを誤りの行とする（`FailedBefore`）。列の 1 割が誤りの本で 16,000 行 9.4 秒 → 1 秒未満。答えは変わらない。**触るときの注意**: 条件の部分が行の上で何になるか（真・偽・誤り・言えない）の決まりを変えたら `FailedOf` の組分けを見直す。速い道に新しい種類の部分を足したら `FailedOf` の `Parts` にも（足さなければ各行に聞くだけで、答えは正しい）。**測りの注意**: 直す前と比べるために `git stash` で Release を作り直した後は、`--no-build` で測らない（前のビルドを測る: 1 度やった）。**確かめたこと**: 全テスト 1,848 件（`FailedConditionTests` に 1 件、`IncrementalBookTests` に 1 件: 直す前に落ちることを見た）。`ScalingProbeTests` に 1 行（列 `tenth`）: 16,000 → 64,000 行で 3.6 倍。ランダム編集 205〜210（486 回、39 分: `trends.soro` の 205 番が 3 通りで各 4 分、前から知られている幅の広いピボットの手順）は全部一致。**次は 211 から**。e2e・`Check-Xlsx` は回していない（拡張にも書き出しの式にも触っていない）。
  - **同じセッションの続き（利用者:「テストに時間がかかるのは、製品に改善の余地が残っているということ？」「確かめて、遅ければ直して」。DESIGN §11.266）**: `SORO_FUZZ_TRACE=1` が手順ごとの時間を部分に分けて言うようにした（`from the one before` = 増分、`anew` = 開き直し、` cells`・` preview` ほか = 書き出し）。**分かったこと**: 深い回の時間の大半はテストの作り（1 手ごとに 3 通りで全部を書き出す。211〜216 の 11,952 手で、計算は 30 分のうち 5 分弱）。製品の遅さは 1 つあった: `trends.soro` の 205 番（HANDOFF は「幅の広いピボットの書き出し」と書いていたが違った）は、`year = this.date`（数と日付）が全行に 1 行ずつ聞かれていた。**比べられない種類**も「どの行でも誤り」として `PastAsker` に入れた（`NeverComparable`: 列に空のセルが無く、種類が違うと確かなときだけ。見立てが外れて条件が成り立つ行が出たら降りる）。開き直し 2.8 秒 → 0.09 秒、その回 52 秒 → 6 秒（Release）。**216 番の食い違い（前からの形）**: `use` で取り込んだ本の所見の順が、見つけた順（増分は先に見る）で変わった → その本のファイルと行の順に並べる。**確かめたこと**: 全テスト 1,849 件、`case-0412`・`reading` の 211〜216 は直した後で一致。211〜216 のほかの 79 件は直す前のビルドで一致（所見の並べ方だけの変更なので回し直していない）。**次は 217 から**。**テストの時間そのものは短くなっていない**（全テスト 3 分半、深い回 25〜39 分）: 短くするならテストの作りを変えることになり、見張りが薄くなる。変えていない。**追っていないもの**: 壊れた本（キーの列が重複だらけ）の上では、セル 1 つの編集でも増分が開き直しと同じだけかかる（合成の本 214 番、Debug で 0.9 秒）。
  - **次の候補**: 新しい試用（r52。Soro-Lab のセッション）。A2（誤差の伝播）は `NumberValue` に触るので先に利用者に聞く。D2（ブラウザ）はまず設計。手引きの長さ（§11.259 の終わり）。

- **2026-12-16、その次のセッション: 0.3.1 のコードレビュー（Soro-Lab の `reviews/20261216-v0.3.1/`、DESIGN §11.267）**。Soro-Lab のセッションから依頼が届いた（表は同じフォルダの `status.md`: A〜L）。始めに見たこと: CI は緑（`2ac6208`）、`25fb97e` は未 push、Lab の `feedback/open/` は F0018 だけ。
  - **直したもの**: A（速い道が「空のセルで言えない and 誤り」の行を落とす: `RestOn` の `unsaid`、`KeptAt`・`KeptInTime` の `thenAsked`・`PastAsker` がその行に全体を聞く。`FailedOn.Unsaid`、`MayFail`）、B（`cumsum` は単位を言った最初の数と比べる）、C（ピボットの `first`・`last` ＋ `at` は並びの順に歩く）、D（対の始まり・終わりのセルが誤りなら誤りを言う。空だけが「終わらなかった」。`RowsHeld.Wrong`）、E（`after`・`before`・`during`・`around`・`at`・`within`・`percentile` の第 2 引数・`last N` の中の `this.` を読むときに断る: SR111）、K の一部（`changed(版 where …)` の条件を今の行にも掛ける、FEATURES に `largest`・`smallest`・`changed`）、I（`ReviewOf031Tests`）、J（`ScalingProbeTests.No_way_of_writing_takes_the_rows_times_the_rows`: 103 通りを 4,000 行で、いつものテストで。+6 秒ほど）、H（ランダム編集に、ディスクのファイルの書き方: BOM あり・なし・Shift_JIS、区切りの変更、CR だけの改行、引用符の中の改行）。
  - **答えが変わる本・読めなくなる本**: A の形で 0 や「行なし」だった集計（誤りを言う）、終わりのセルが誤りの対への `at`・`during`（誤りを言う）、`changed(… where …)` の条件の外の行（偽になる）、時の節などに `this.` を書いていた本（SR111。見本には無い）。
  - **触るときの注意**: (1) 速い道が行だけを読む部分を `RestOn` で聞くとき、「言えない」だけの行（`unsaid`）を捨ててよいのは、条件のほかの部分がその行で誤りになりえないときだけ（列と尋ねる側の値を比べる部分と時の部分だけの条件）。尋ねる側を読む一般の部分（`asked`）を見つけた行に聞く道と、どの行でも誤りの部分を持つ `PastAsker` は、言えない行にも全体を聞く。(2) `PastAsker` の候補は `MayFail`（`FailedOf` の組）で出す: 組に新しい種類を足したら `FailedBefore` と両方が通る。(3) `HeldRows` は時を言えない行を `Wrong` に持つ（null は全行が言えないとき）。`at` を条件に持つ `FailedOf` は、`Wrong` があれば各行に聞く（`pure = false`）。(4) 式が立っている所で 1 度読むもの（時、`within`、`percentile` の P、`last N`）をパーサーに足したら `Here(…)` を通す。
  - **確かめたこと**: 全テスト 1,866 件。ランダム編集 217〜222（H の語彙を足す前の版で。486 回、30 分）は全部一致。H の語彙を足した版で 223〜228（486 回、38 分）: 485 回が一致、**226 番の `schedule.soro`（open）で前からの食い違いが 1 件**: 祝日の表が作られる前に読んだ暦の SR215 が、暦として覚えられていた（`Workbook.Calendar.cs` の `CalendarOf`。直した。226 番の `schedule.soro` は 3 通りとも一致）。バイトの変化（BOM・Shift_JIS・区切り・CR・引用符の中の改行）による食い違いは出ていない。**次は 229 から**（223〜228 を直した後に通しでは回し直していない）。A は、直す前のコードで新しいテストが落ちることを見た（`git stash` で核だけ戻した）。e2e・`Check-Xlsx` は回していない（拡張にも書き出しの式にも触っていない。色付けも変わらない）。`ScalingProbeTests` の全体は静かな窓で（前からの宿題のまま）。手引きは変えていない（`this.` を時の節に書かないことは前から書いてある。`write` は上限の際）。MCP サーバーを作り直して入れ直すまで、AI が使う版は前の読み方。
  - **しなかったもの（利用者が決める・別の仕事）**: F（MCP の roots の fail-open と、query・explain で上書きの守りが解けること: 意図した形。注入への備えにするかは利用者）、`true or 未知の名前` が真になること（名前を本を読むときに確かめるかの話）、名前つきの `mark` の元がピボットのときの ★、L（巨大入力の初回の計算とメモリ: 静かな窓で測る）。
- **同じセッションの続き（利用者:「G をやって」。DESIGN §11.268）**: 書き出しの間に届いた、その本への要求を、メッセージを読む所に渡す前に順番待ちにした（`Server.InTurnRpc` が `DispatchRequestAsync` を上書き、`Document.Turn`）。前は `Find()` がメッセージを読む所で書き出しの終わりを同期で待ち、ほかの本・グリッド・`shutdown` まで止めていた。ハンドラは変えていない。`Find` の `busy.Wait()` は、書き出しが始まる瞬間に届いた要求のために残してある。**触るときの注意**: 本を丸ごと読む長い仕事を足すなら `Long(doc, …)` を通す（`Busy` が立ち、その本への要求が待つ）。要求が本を名指すのは引数の `uri`（`WaitsForBook` が見る）: 別の名前で本を名指す要求を足すと、待たずに入る。テスト用の口は `Server.BeforeReadingWhole`。**見ていないもの**: 実物の VS Code で、PDF の書き出しの間に貼り付け・並べ替えをすること（画面）。
- **2026-12-17、次のセッション: 誰も呼ばれていない名前を、行を読む前に式について言う（DESIGN §11.269。0.3.1 のレビューの K の「`true or 未知の名前`」）**。始めに見たこと: CI は緑、未 push は 4 つ（`25fb97e`・`3914bfa`・`8cbe539`・`9edad24`）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い。レビューの「仕様の確認事項」を実物で確かめると、黙って誤る形だった: **`check count(errors where levle = "Fatal") = 0` が、`errors` が 0 行の日に成り立つ**。`and` の片側が全行で偽のとき（左右どちらでも）、`if` の読まれない枝、`??` の後ろ、0 行の表の列も同じ。名前を引くのが評価器だけで、行がそこを読んだときにしか言わなかった。
  - **決まり**: 式は計算する前に 1 度たどり、名前を「読まれる所」で引く。未知が 1 つでもあれば、その式の答えは、どの行でもその誤り（check は成り立たない、値は誤り、列は全行。0 行の表の列は `NamesOfNoRows` が言う）。知らない関数（SR216）、`by`・`first`/`last` の `sort` の無い列（SR213）、`T.列` の無い列も。
  - **作り**: `Soro.Core/Workbook.Names.cs`（`WrongName`・`NameWrong`・`PathWrong`・`AggregateWrong`・`ScalarWrong`）。集計が読む表は `Aggregate`・`RowOf` と同じ順、名前は `EvalPath` と同じ順、文面は同じ関数（`UnknownName`・`OfAsking`・`NoFunction`: `Eval.cs` から切り出した）。答えは作っている単位に覚える（`Calc.Named`・`Name`: 4 つの輪）。入口は `Formed`（式の列、`GetCell` から）、`Settle`（値）、`Check`、`RowsKept`（表の `where` の全体）、`CheckMarks` の条件、fit、問い（`Worked`、`Kept`）。
  - **触るときの注意**: (1) **評価器の名前の引き方・集計が読む表の決め方・関数の引数の読み方を変えたら、`Names.cs` も直す**。多く言う向きの直し忘れは、Debug の全テストが落とす（`Workbook.NamesAgainstRows`: 未知と言った式もそのまま計算し、未知と言った名前・関数を行が何かとして読めたら例外。`Soro.Tests/NamesAgainstRowsSetup.cs` が全テストで立てる）。少なく言う向きは落ちない。(2) 新しい関数を `Scalar` に足したら `Names.cs` の `Scalars` にも（足さないと、その関数を「知らない関数」と言い、上の見張りが落とす）。引数を全部その場で読むなら `OfTheRow` にも（足さなければ引数の中の名前を見ないだけ）。(3) `Named` は見つけた列も事実に記録する（`HasColumn`）。`t.Find` だけで済ませない: セルを読まないので、列が消えても単位が作り直されない。表の `Rows` は記録しない（チャンクの使い回しを失う）。(4) 分からない所では `untold` を立てて何も言わない（まだ作られていない表、作れなかったピボット: `Unsure`）。
  - **答えが変わる本**: 未知の名前・関数を読む式で、行がそこを読まずに数や ✓ になっていたもの（誤りになる）。見本に当たるものは無い。
  - **言わないまま残るもの**（§11.269 の終わり）: `exclude` の条件、0 行の元の表の `where`、複数の元の表の `元.列`、点の後ろの 2 つ目から、SR206・SR207・SR208。行が読めば言う。
  - **しなかったもの**: 名前つきの `mark` の元がピボットのときの ★（`MarksOf` はピボットに印を持たせない作り。行の集まりとしては読める）。
  - **その深い回（229〜234、81 件 × 6 回 × 24 手、40 分）で見つけた前からの食い違い（DESIGN §11.270）**: 234 番の「open」の 5 冊が、手順 23「CSV の区切りを `;` に替える」で落ちた（§11.269 を外した版でも同じ: `git stash` で確かめた）。**エディタで開いた CSV は、区切りを見分けずコンマで読まれていた**（セミコロンの CSV が、開いた瞬間に本の中で 1 列になる）。`CsvTree.Read(text, extension)`・`Reread(extension)` を足し、言語サーバーの `didOpen`・`didChange` と試験台を替えた。**開いたファイルの木を作る所を足すときは `CsvTree.Parse(text)` でなく `Read`、`WithChange` の後は `Reread`**。
  - **確かめたこと**: 全テスト 1,894 件（`NamesTests` 24 件、`OpenFileSignTests` 3 件を含む。Debug、名前の見張りつき）、e2e（`-Build`、`npm run build` の後）は全部通った、`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。229〜234 は、234 番の 5 冊（区切り）のほかは一致（その 5 冊は直した後に 234 番だけ回して一致）。**最後の形（知らない関数と区切りの直しを含む）での深い回 235〜240（81 件 × 6 回 × 24 手、32 分）は全部一致。次は 241 から**。
  - **見ていないもの**: `Check-Xlsx`（書き出しの式は触っていない）、速さ（`GetCell` に、単位の覚えを見る数個の比較が足された: 静かな窓で `Soro.Bench` と `ScalingProbeTests` の全体を。いつものテストの中の 103 通り × 4,000 行は通った）、VS Code の画面（セミコロンの CSV を文字のエディタで開く）。MCP サーバーを作り直して入れ直すまで、AI が使う版は前の読み方（未知の名前が黙って通る）。Release のビルドには名前の見張りが無い（Debug のテストだけ）。
- **2026-12-17、その次のセッション: §11.269 が「言わないまま残るもの」と置いた穴を埋めた（DESIGN §11.271）**。始めに見たこと: CI は緑（`9edad24` まで。`2842331` は未 push）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い、0.3.1 のレビューの残りは F（利用者の判断）・L（静かな窓）・K の細部。roadmap の残りは利用者に聞くもの（A2）と設計から（D2）なので、前の回が訳つきで残した穴を、実物で再現してから直した（どれも黙って誤る形だった: 表は DESIGN）。
  - **入れたもの**: (1) 元が 0 行の `where`（表・ピボット・行の集まりの印）が未知の名前を言う（SR233「cannot be told for any row of 'errors' (it has none now)」。前は `table fatal from errors` ＋ `where levle = …` が黙り、`check count(fatal) = 0` が ✓）。(2) `exclude` の条件の未知の名前（SR201、その `exclude` は何も除かない。前は警告「no row is so」、`or` の片側なら黙って除いていた）と、条件が言えない行（SR273 の誤り: 何行・最初・訳）。(3) 0 行の元の、元ごとの式（`other = levle`）。(4) 値でない名前を式について言う: 表だけ（SR206）、行を読んでいない表の `表.列`（SR207）、ピボットの行の上の元の列（SR208）。(5) 行の集まりの印の条件の誤りは 1 度だけ（的外れな案の文と `BookParser.NamedMarkName` を消した）、行の集まりを値として書いたときの SR206 は `first(切断)` を言う。
  - **答えが変わる本**: 未知の名前を `or` の片側に書いた `exclude`（除いていたセルが計算に戻る）。ほかは誤りを言うようになるだけ。見本に当たるものは無い。
  - **触るときの注意**（DESIGN §11.271 にも）: (1) 時の節（`after`・`before`・`around`・`during`・`at`）の後ろの、表だけの名前は「尋ねている行」で、`ScalarWrong` はたどらない。**全テストの見張り（`NamesAgainstRows`）はここを捕まえない**（`MomentOf` が読み、`Eval` を通らない）: 時の節の読み方を変えたら `ScalarWrong` の頭を見る。(2) キーの無い表・キーの数が合わない表の `[ ]` の中は読まれない（SR211 が先）: `PathWrong` の `keysUnread`。(3) SR206〜SR208 の文面は `TableAlone`・`WholeColumn`・`OfSeveralRows`（評価器と `Names.cs` が同じものを呼ぶ）。(4) `ExcludeWrong` は `(Code, Message)?` を返す。未知の名前の確かめは最後（その前の 3 つを越えた条件だけがファイルの列を読む）。
  - **言わないまま残るもの**（訳は DESIGN）: `列.その先`（`時刻.dat`: 値の種類で決まり、空のセルでは空）、複数の元の表の `元.列` の無い列、キーの無い表の `T[…]` と fit の `[ ]`（0 行の表の上）。
  - **確かめたこと**: 直す前の版で 6 冊の本が黙ることを CLI で見た。全テスト 1,908 件（`NamesTests` に 14 件。Debug、名前の見張りつき）。1 度目の通しで 8 件落ち、上の注意 (1)(2) を見つけた。`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。ランダム編集 241〜246（81 件 × 6 回 × 24 手 = 486 回、31 分。最後の形で）は全部一致。**次は 247 から**。
  - **見ていないもの**: e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）、速さ（`exclude` の輪は `Chooses` が 1 つ増えただけ、`PathWrong` は頭で `[ ]` の表を 1 度見る: 単位ごとに 1 度の道）。手引きは変えていない。MCP サーバーを作り直して入れ直すまで、AI が使う版は前の読み方。

- **2026-12-17、同じ日の続き: ブラウザで動く形（roadmap D2）の下調べと設計の案（DESIGN §11.272）。コードは足していない**。先に、§11.271 の最後の形で全テストを通し直した（1,908 件、0 件の失敗）。
  - **分かったこと**（作業用のフォルダで試した。リポジトリには無い）: `Soro.Core` も言語サーバーも、コードを変えずに WebAssembly（`Microsoft.NET.Sdk.WebAssembly`、workload なし）で動く。見本の 26 冊は手元の CLI と同じ報告。サーバーは本を開く・hover・表の行・並べ替え・グリッドの保存・xlsx の書き出しまで答えた。20 万行の最初の計算は 9 秒前後で、手元の 5 倍ほど（静かな窓の数字ではない）。配る大きさは 5.1 MB（brotli）。
  - **引っかかった所**: (1) `JsonRows` と `BookModel.ToJson` のリフレクションの JSON（設定 2 つで通る。筋は生成コード）。(2) スレッドが 1 本: 計算の間サーバーは答えず、見捨て・進み具合・solve の中止が効かない（Worker に置けば画面は固まらない）。(3) `soro-lsp` は実行ファイルなので、他のプロジェクトから読むには本体をライブラリに分ける。(4) `Soro.Charts`（SkiaSharp）は持ち込まない。
  - **案**: 下の層（サーバーを Worker で動かす `Soro.Web`）と上の層（画面）に分ける。画面は (A) vscode.dev の拡張（今の拡張に `browser` の入口）を先に、(B) Soro だけのページは (A) で足りないと分かってから。ファイルは Worker のメモリへ写し、書いたものを書き戻す。AI（MCP）はブラウザに来ない。段取りと「分かっていないこと」は DESIGN。
  - **利用者が決めた（同じ日）**: D2 はいま作らない。ログ分析ツールとして使えるようになってから検討する（下の項）。AOT を測るには `dotnet workload install wasm-tools`（手元に入れるもの）が要る。
  - **もう一度試すとき**: `Microsoft.NET.Sdk.WebAssembly` のプロジェクトから `Soro.Lsp` を読み、`JsonSerializerIsReflectionEnabledByDefault`＝true、`ValidateExecutableReferencesMatchSelfContained`＝false、`TrimmerRootAssembly` に `Soro.Core` と `soro-lsp`。`[JSExport]` で `Server.Listen(出る流れ, 入る流れ)` を起こし（`System.IO.Pipelines` の `Pipe` 2 本）、node から `_framework/dotnet.js` を読んで文を送る。

- **2026-12-17、同じ日の続き: 静かな窓で測り、行 × 行だった 3 つを直した（DESIGN §11.273）**。利用者が静かな窓をくれた（CPU 2〜6%）。
  - **測ったもの**: (1) `ScalingProbeTests` の全体（103 通り、16,000・64,000 行、Release、2 分半）。宿題だった compare の 2 行・`during`・`at` は行に比例。(2) `Soro.Bench`（1 万・10 万・100 万行。100 万行の最初の計算 1.5 秒、1 文字のあと 19 ms、`names:` の数字）。(3) 0.3.1 のレビューの L: 200 万行・74 MB の本の最初の計算は 7.4 秒、メモリの山 2.0 GB（workstation GC で 1.65 GB。ファイルの 22〜27 倍で、ごみ集めの設定ではほぼ変わらない）。行ごとの列の評価は全体の 39% で、Lab の `speedup.md` の判定では「列ごとの評価の提案は後に回す」。**先に当たるのは時間よりメモリ**。セルの持ち方を変えるかは決めていない。
  - **直したもの**（25.6 万行で 1 分超・18 秒・37 秒 → 2〜3 秒。答えは同じ）: (1) `KeptByMatch`: 索引で見つけた行を条件の残りで絞るのを、尋ねる行ごとでなく値ごとに 1 度（`_keptOfFound`）。(2) `KeptByAsker`: 等しい列があれば、ほかが 2 つ以上でも組の中を 1 つ（時、なければ最初の大小の列）で二分で探し、残りを見つけた行に当てる。(3) `FirstOrLast` のピボットの `at`: 尋ねる行ごとに `Listed` で並べ直していた（§11.267 の C で入った）のを、並びの何番目かをピボットごとに 1 度（`PlacesListed`）。
  - **触るときの注意**: いつものテスト（4,000 行で 2 秒）は、係数の小さい行 × 行を捕まえない。**速い道を足したら、静かな窓で `SORO_PROBE_ROWS=64000,256000` を回す**。25.6 万行で 25 秒を越えると「given up」と出る。どの列かは、CLI で列を 1 つずつの本にして測り、`dotnet-stack` で見る（道具は作業用のフォルダに入れた: 残っていない）。
  - **確かめたこと**: 全テスト 1,910 件のうち 1,908 件（直した後）と、新しい `RowsFoundOnceTests` 2 件（直した道の答えを、`or false` を付けて 1 行ずつ尋ねたものと突き合わせる。直す前のコードでも通る）。ランダム編集 247〜252（81 件 × 6 回 × 24 手 = 486 回、33 分）は全部一致。**次は 253 から**。
  - **見ていないもの**: 3 つを直した後の `ScalingProbeTests` の全体（直した 3 つと近い 5 つだけ、CLI で 6.4 万・25.6 万行）、e2e、`Check-Xlsx`、MCP 経由。直していない行 × ピボットの行、等しい列も時も無い大小 2 列は DESIGN。
- **2026-12-17、利用者が決めた向き: 最優先は、自社のテクニカルサポートのエンジニアにログ分析ツールとして勧められる形にすること。ブラウザ版（D2）は、ログ分析ツールとして使えるようになってから検討する**。§11.272 は案のまま置く。同じ日の言葉:「今、利用者は私しかいないから、私の使い方はあまり参考にしないで」（機能の要否を、使われた実績や「実在の人が言ったか」で測らない。賭けと噛み合うか、保つ借金で見る）。roadmap の E（zip、`use`、`soro new`、AI に渡した記録、拠りどころ）はこの相手のためのもの。Lab の `proposals/personas/support-logs.md`・`skeptic-support.md` の筋書きは、記事のコードを Soro で動かしていない: 実物で頭から通すのが次の仕事。
- **2026-12-17、同じ日の続き: サポートの筋書きを実物で通し、見つけた 5 つを直した。CI の赤も直した（DESIGN §11.274）**。
  - **通したもの**: 作り物の問い合わせ（zip: エージェントのログ 3 本、UTC のサービスのログ、Shift_JIS のイベントログの CSV、37 分の沈黙、URL のトークン）を、Release の `soro` で `inspect` → `new` → `zone`・`pair gap`・`mark`・ページ・検算 → 書き出し（md・html・docx・pdf・xlsx）。
  - **直したもの**: (1) `soro new case.zip` が本を書かなかった（`Inspector.NewBook` が zip をフォルダとして扱う、`AsFolder`）。(2) `mask secrets` が `?token=`・`sig=`・接続文字列のキー・`Basic`・`ghp_` などを隠さなかった。下書きの本は、秘密らしいものがあれば `mask secrets` を書く。(3) `soro inspect app.log`（フォルダ名なし）が落ちた。(4) イベントログの CSV の `レベル`・`メッセージ` が全体の表に来なかった。`level()` が日本語の重さを読む。(5) `inspect` の日時の範囲が文字の順だった。テストは `SupportCaseTests`（18 件）。
  - **CI の赤（`273c931` の push）**: §11.271 の `keysUnread` が表のキーをじかに見て、増分の記録をしていなかった（`KeysOf` に）。**Debug のテストは名前の見張りが行を読み直すので、記録の漏れが隠れる。手元でも Release で全テストを回す**（§0 に足した）。§11.271 の後の深い回（241〜252）は Debug だった: その後、Release で深い回 253〜258（486 回、19 分）を回し、全部一致。**次は 259 から**。
  - **残っていること**: イベント ビューアーがそのまま書き出す CSV（見出しに空白）の実物、拡張を入れた VS Code と MCP 経由での通し、所見 SR270 が窓の長さにも出ること。訳は DESIGN。
  - **次の候補（最優先の筋で）**: 実物の製品のログで同じ通しをする（Lab の試用。AI なしの入口と、AI ありの両方）。手引きの長さ（`tasks:logs`・`tasks:logs2` で 1.5 万トークン）。巨大なログの最初の読みとメモリ（§11.273 の 3）。サポートのエンジニア向けの文書は書いた（`docs/SUPPORT_LOGS.md`: この通しをそのまま、zip から回答のページ、次の問い合わせの `use`、AI に渡す前に。英語。README から 2 か所で引く。`use` ＋ 名前つきの `folder` の例も実物で確かめた）。日本語の版と、同僚に渡す形（社内の製品のログでのひな形の本）はまだ。
- **2026-12-17、次のセッション: 52 回目の試用（Lab の `trials/r52_20261217`、DESIGN §11.275）。行が表す時を半開区間に**（途中で利用者:「half open interval のような考え方がほしい」）。
  - **決まり**: 対の行・ピボットの行は時 `[始まり, 終わった瞬間)`。`before 行`・`during 行`・`after 行` がどの行も 1 度だけ・漏れなく分ける。終わった対・ピボットは最後の行の次の瞬間まで（最後の行は区間のもの）、終わらない対は次が始まるまで、**沈黙（`gap`）は前の行の次の瞬間から後の行まで（両端の行は沈黙のものでない）**。`after 対の行` は終わった後（始まりの後は `after 行.開始`・`after 途絶.前`）。ピボットの行の `after`・`before` は新しい。表は DESIGN。
  - **入れたもの**: (1) 上の決まり（`Lasting`・`LastingOf` が `(Began, Over?)`、`Held` がティックの半開区間、`MomentOf` が対・ピボットの行を `Held` から読む）。(2) 時・`within` の後ろも `and` で条件が続く（`ExprParser.Moment`: 時と長さは足し算・掛け算・`??` まで。後ろの `or` は断る）。(3) 外れた `count(…) = 0` の `after 印`（印が 1 行）に、最初の行が何秒後かと `after first(RUNS at 印)` の書き方（`AfterALine`）。(4) **SR280**（情報）: `時刻 > X.前 and 時刻 < X.後` が `during X` とちょうど同じとき言う（`BetweenEnds`、式とページ）。(5) **overview の「Written only while another was silent」**（`Workbook.Apart`）。(6) 問いの `around 表 where …).列` の括弧忘れの文面、SR271 の文面。
  - **答えが変わる本（黙って変わる）**: `after 対の行`・`after 沈黙の行`（始まりの後 → 終わった後）、`during`・`at` の沈黙（両端の行を含まない）、`before 沈黙の行`（前の行を含む）。**r52 の本の `mark 更新後起動 = first(… after 途絶)` は別の行になる**（`after 途絶.前` と書く。本は記録なので直していない）。手引きの同じ例は直した。
  - **触るときの注意**: 行の時を読む所は `Held`／`Lasting` を通す。区間は半開（`<` 終わった瞬間）。両端を含むティックで数える輪（等しい列＋時の道）だけ、その場で `Over - 1`。時を言う語をパーサーに足したら、その後ろは `Moment()` で読む（`Coalesce()` で読むと後ろの `and` を呑む）。
  - **手引き**: `write` の 4 章の 2 行（`after`、`during`）と 3.9 の `gap`、`tasks` の沈黙・`after`/`before` の段・check の節・overview の段。**`write` は上限の際**（64,037 字で 1 度落ち、`first(TABLE after ROW where …)` の例を削って収めた）。
  - **しなかったもの**: 下書きの対の列名（`開始`・`終了`）の変更、式の中の括弧忘れの見分け、`around 行` を区間の前後にすること。
  - **深い回で見つけて直した前からの食い違い 3 つ**（どれも核を戻した版で同じに落ちることを `git stash push Soro.Core` で確かめた。DESIGN §11.275 の終わり）: 263 番（複数の元の表の列が誤りになっても、前の版の ★ の行を受け取った → 印の単位が列の並びも記録: `MarkedNow` の `Listed(FactKey.Columns, t)`）、269 番（SR211 の文の例の場所が、表に行ができても作り物のまま → `RowsNoted`）、269 番（セルの `at` が、上に行を差し込んだ後も前の行番号 → `PlaceName(…, lines: true)`）。
  - **確かめたこと**: 全テスト 1,933 件が Release と Debug で通った（`FiftySecondTimeTests` 5 件を含む。最後の形で）。ランダム編集（Release、81 件 × 6 回 × 24 手）: 259〜264 は 263 番の 15 件のほか一致、265〜270 は 269 番の 7 件のほか一致、直した後に落ちた本だけ同じ番号で回して一致、**最後の形での 271〜276（20 分）は全部一致。次は 277 から**。実物のログ（`F:\tmp\Logs`、r52 の本）で、`before`＋`during`＋`after` が行数に一致、`during 途絶` の心拍 0、`robot overview` に `Connect timed out` 26,880 行の「互い違い」（Debug で 4.8 秒）。
  - **見ていないもの**: e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）、`ScalingProbeTests` と overview の速さ（静かな窓で。overview は行ごとに形をもう 1 度読む）、MCP 経由（`soro-dev` では通していない）、VS Code の画面。MCP サーバーを作り直して入れ直すまで、AI が使う版は前の読み方: **入れ直す前は `after 対の行` が始まりの後、入れ直した後は終わった後**。Lab の `trials/README.md` に r52 の行を足した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **次の候補**: 新しい試用（r53）で、`after first(稼働 at 停止)` と `during 途絶` が手引きどおりに書かれるか、overview の「互い違い」が読まれるか。手引きの長さ。
- **2026-12-17、その次のセッション: 53 回目の試用（Lab の `trials/r53_20261217`、DESIGN §11.276）。文法を 3 か所、1 つの書き方に揃えた**。r52 の宿題 3 つ（上の「次の候補」）はどれも手引きどおりに書かれ、断り 0・ページの check 4 つは最初から ✓。始めに利用者から:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」（4 度目。古い形を消して置き換える）。
  - **決まり 1: 集計の括弧の中では、尋ねる行はどこに書いても `this`**。時の節（`after`・`before`・`during`・`around`・`at`）の後ろ、`within`、百分位でも `this.列`（`after this.開始`、`at this.時刻`）、行そのものは `this`（`during this`、`during this to next`、`after this`）。**§11.257・§11.267 の E（時の節は裸の名前、`this.` は断る）を逆にした**。対・ピボットの `col` で表の名前だけを「この行」と読むのをやめた（`during サービス稼働` は SR206 で `this` を言う。表の名前はどこでも表の全部）。裸の列名は SR201 で `this.列` を言う。印・値は今までどおり名前だけ（`after 再起動`）。`by` は変えていない。`last N` の N は書かれた数か本の値だけ。
  - **決まり 2: `has`・`starts`・`ends`・`has word`・`line has` の後ろのリストは `any` か `all` を必ず書く**。裸のリスト `has ("a", "b")` は断る（`has` では「どれか」、`line has` では「全部」だった）。否定は `not has any (…)`。SR263 は消した。
  - **決まり 3: 行の名前は `mark`、行でないものは `value`**。ピボットの行・本に書いた行の `mark` も名前になり、その表で ★ が付く（`Marks.Rows`・`NamedMarkRow`）。`value 名前 = 行` と、行でない `mark` は **SR281**。プレビューで名前つきの印を外すと、`value` に書き換えずに行ごと消す（本がその名前を読んでいる間は外さない: `GridEditor.Mark`）。
  - **しなかったもの**（訳は DESIGN）: 沈黙の行の `.時刻` を隠すこと（手引きが `途絶.時刻` を教えるのをやめ、`前`・`後` を書かせる）、`page` の中の名前つき check、問いの答えの既定の列を狭めること、`around` の時刻ごとの行数、`表.列` で尋ねる行を読む形を断ること（同じ日に揃えた: 下の「続けて」）。
  - **合わせて直した前からの不具合**: `percentile(t.数, 率)` の率が尋ねる行の列のとき、最初に尋ねた行の答えを全行に配っていた（`OfWholeColumn`）。
  - **読めなくなる本・答えが変わる本**: 時の節・`within`・百分位に尋ねる行の列を裸で書いた式（SR201）、`during 表の名前`（SR206）、裸のリストの `has (…)`・`not has (…)`、行の `value`（SR281）。黙って変わるのは、時の所の裸の名前が本の値でも尋ねる行の列でもあるとき（前は列、今は値）だけ。見本（`samples/`）に当たる式は無かった。r53 の本（Lab の記録）は古い書き方のまま: 3 か所を直すと実物のログで主張 4 つが成り立つ（CLI で見た）。
  - **触るときの注意**: (1) 集計が 1 度だけ読むもの（時、`within`、百分位、`last N`）を足すなら `Eval(式, ctx.Asked())` で読む（`Ctx.Asking`: `this` はその行、裸の名前は列でない）。`Names.cs` の同じ所も `Asked()`。(2) `Ctx` の写しを作る所は `Asking` を保つ（`Quiet`・`Amid`）。集計に入る所は `Plain()`（`Eval` の `CallExpr` の頭、`NameWrong`）。(3) 尋ねる行によらないかは `SameForEveryRow`。答えを覚える道（`OfWholeColumn`・`OfItsGroup`・`RowOnce`）に、尋ねる行の値が入りうる引数を足したら通す。(4) ピボットの ★ は `MarksOf` が名前つきの印の行だけを持つ（条件・場所は今もファイルの表だけ）。
  - **手引き**: `write` の 4 章（決まりの文、`after`・`around`・`during`・`at`・`all` の行）、3.6 の印の表（`value NAME = ROW` の行を消した）、リストの文。`tasks`: 「Within first(TABLE where …)」の段を書き直し、対・ピボット・沈黙の節の例、`old: ""` でページを足す 1 文、`途絶.時刻` を教える文を言い直した。**MCP サーバーを作り直して入れ直すまで、AI には古い手引きが見える: 入れ直す前の版は `after 開始`・`during 表の名前`・`has (…)`・行の `value` を読み、入れ直した後は断る**。
  - **確かめたこと**: 全テスト 1,935 件が Debug（名前の見張りつき）で通った。Release は 1 度目の通しで 1 件（手引き `write` が 64,028 字）が落ち、2 文を縮めて、その組（`TwentyFirstTimeTests`・補完・LSP の 118 件）を Release で通した（Release の通しは回し直していない: 縮めたのは手引きの文だけ）。ランダム編集 277〜282（Release、81 件 × 6 回 × 24 手 = 486 回、20 分）は全部一致。**次は 283 から**。`npm run build`・`npm run unit`（14 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った。`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。実物のログ（`F:\tmp\Logs`）で、r53 の本は古い書き方のままだと SR206・SR201 が直し方を言い、3 か所を直すと主張 4 つが成り立つ（CLI、Debug で 8 秒）。色付けの正規表現は node で `during this`・`this.x`・`at this)` に当たり、`where this = 1` に当たらないことを見た。**テストの式の書き換えのやり方**（次に文法を置き換えるとき）: 古い書き方に当たった式と位置を環境変数で記録する一時コードを評価器に入れ、全テストを回し、記録から式を機械的に書き換える（組み立てる式は手で）。3 回の通しで 204 通り → 0。**手引き `write` は上限の際のまま**（63,98x 字）。
  - **見ていないもの**: VS Code の画面（`this` の色: `during this` の後ろも色が付く正規表現にした。補完は時の語の後ろで点なしの `this` を入れる。ピボットのタブの ★ と名前、印を外したときの知らせ。VSIX の作り直しが要る）、`Check-Xlsx`（書き出しの式は触っていない: 時を言う列は値）、`ScalingProbeTests` の全体を静かな窓で（`first(T where … after 印)` は 1 度だけ探す道に乗るようになった。遅くなる向きの変更は無い見込み）、MCP 経由（`soro-dev` では通していない。CLI で通した）。Lab の `kits/` の文に古い書き方があれば Lab のセッションが直す。
  - **続けて（同じセッション、DESIGN §11.277）: 表の名前は表。外で尋ねている行は `this`・`this.this` だけ**。`count(実行 where 時刻 < 稼働.開始)` の `稼働.開始`（尋ねる行を表の名前で読む形）を断り、`this.開始` を言う（SR207）。2 つ外の行は `this.this.列`（その外も重ねる）。`表.列` は「その表の列」: 読んでいる行がその表のものならその行の列（`count(T where T.x > 1)`、`量.量`）、でなければ列の全体。`join` の別名の列は自分の行のものだけ、尋ねる行のものは `this.顧客.名前`。**利用者の物差し（同じ日）:「既存の .soro ファイルの形は考慮すべきではない」**: 文法の形を決めるとき、既存の式で何が何回使われているかを数えて根拠にしない（数えるのは、テストの式を書き直す道具としてだけ）。**触るときの注意**: `EvalPath` に、名前を外の文脈へ探しに行く輪を足さない。外の行は `OfAsking` だけが読む（`Hops`・`RowFurtherOut`）。**その深い回で見つけて直した前からの食い違い（288 番）**: 時刻の列が無い表で `after` を尋ねる列と、それを `sum` する列。開き直した本だけ SR305「自分自身に依存」と言った。時刻の列を探している間の仮の答えを、`Remember` の覚え（列全体の集計ほか）が抱えたまま残っていた → 覚えに作り方を持たせ（`Calc.Again`）、次に使うとき（`Recall`）に作り直す。変更前のコミット（`822f86a`）を別の場所に取り出して同じ答えが出ることを見た（`git worktree add --detach <スクラッチ>\wt 822f86a` → そこで `dotnet build Soro.Cli`: 文法が変わって `git stash` で比べられないときの比べ方。終わったら `git worktree remove`）。**`Remember` の覚えを使い回す所は、必ず `Recall(known)` を通してから `known.Made` を読む**。**確かめたこと**: 全テスト 1,936 件が Release と Debug で通った（最後の形で）。e2e（`-Build`）は全部通った。ランダム編集（Release、81 件 × 24 手）: 283〜288 は 288 番の 6 回のほか一致（480 回）、直した後の 288〜294（7 回、567 回、24 分）は全部一致。**次は 295 から**。見本と、実物のログの r53 の本（新しい書き方）は答えが変わらない。**見ていないもの**: `Check-Xlsx`（Excel への書き出しで、外の行の `表.列` は値になる: 見本には無い）、静かな窓での速さ（`EvalPath` の外への輪は消えただけ）。
  - **試して、やめたもの（同じ日）**: 自分の行の列を表の名前つきで書く形（T の下で `col x = T.b`）を断ること。「集計がなめている行では `T.b`、式が立っている行では `b` だけ」と分けてみたが、`(ジョブ where ジョブ.終了 = empty).開始` や問いの `T where T.x = 1` は「その行そのもの」の上で読まれ、書く人から見える線が引けなかった。コードは戻した（コミットしていない）。決まりは「`表.列` は、読んでいる行がその表の行ならその行の列」の 1 つのまま。訳は DESIGN §11.277 の終わり: 次に揃えようとする前に読む。
  - **次の候補**: 新しい試用（r54）で `this` が時の節でも手引きどおりに書かれるか、`mark` がピボットの行に書かれるか。手引きの長さ。
- **2026-12-17、その次のセッション: 実物の製品のログを AI なしの入口から通した（DESIGN §11.278・§11.279）**。始めに見たこと: 未 push は 6 つ（`a6de2ce`〜`f939d00`）、CI の最後の走りは `273c931` で赤のまま（直しは未 push の `a6de2ce`: push の後に `gh run list` で見る）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い（Lab の `trials/r47`〜`r53` と `trials/README.md` は未コミットのまま）。
  - **通したもの**: `F:\tmp\Logs`（25 ファイル・48 MB）を Release の `soro` で `inspect`（9 秒）→ `new`（5 秒）→ 問い → `pair 沈黙`・`mark 途絶`・ピボット・check → ページ → 書き出し（md・html・docx・pdf、`--evidence --sources`）。本はスクラッチに書いた（`soro new FOLDER BOOK.soro`: フォルダの隣には書いていない）。断りはページの ` ```md ` を忘れた 1 回だけ。
  - **直したもの**: (1) overview の「Written only while another was silent」が、最初の 1 つを貼れる塊で言う（`pivot 稼働 …`・`runs(時刻 gap 10min)`・`最初`・`最後`・`その間`・`check sum(稼働.その間) = 0`。前は `where …` と `gap SPAN` を埋める散文）。塊は overview が数えたものと同じことを言う: 貼った本の check は成り立つ（テストと実物で見た）。(2) SR270 は、ページの式に書いた長さと同じ長さ（`within 30s` の隣の「30 秒」）を言わない（§11.274 の残り）。
  - **触るときの注意**: overview の沈黙の数え方（境、`>=`、書き手の列）を変えたら、塊（`Overview` の `claim` の所）も同じに直す。テストは塊を切り出して本に足し、check が成り立つことを見る。
  - **確かめたこと・見ていないもの**: 全テスト 1,936 件が Release と Debug で通った（最後の形で。件数は前と同じ: 既存の 2 つのテストに足した）。実物のログで、overview の塊を貼った本の check が成り立つこと、SR270 が `30 秒`・`10 分` に出ていたこと（直した後の実物の本では見直していない: テストで見た）。ランダム編集は回していない（overview の文と所見 1 つだけ。増分の作りは触っていない。**次は 295 から**のまま）。e2e・`Check-Xlsx` も回していない（拡張にも書き出しの式にも触っていない）。MCP サーバーを作り直して入れ直すまで、AI には前の overview。
  - **しなかったもの**: `runs(時刻 gap usual)`（訳は §11.278）。下書きの列名 `タグ2`・`タグ4` の番号飛び。
  - **`docs/SUPPORT_LOGS.ja.md` を書いた**（英語版の訳。コマンドと出力は英語版と同じもので、訳では回し直していない。英語版と README から引く）。**英語版を直したら日本語版も直す**。
  - **次の候補（最優先の筋で）**: 同じ通しを AI あり（MCP、r54）と、拡張を入れた VS Code で。同僚に渡すひな形の本（社内の製品のログ用。**公開のこの repo には入れない**: 実物のログの書式と名前が入るので、Soro-Lab か社内の置き場に。`F:\tmp\Logs` の下書きが元になる: 名前つきの `folder`、`タグ2` などの列名を付け直したもの）。イベント ビューアーの CSV の実物。手引きの長さ。巨大なログのメモリ（§11.273 の 3）。
- **2026-12-17、その次のセッション: 54 回目の試用（Lab の `trials/r54_20261217`、DESIGN §11.280）。同じ通しを AI あり（MCP）で**。始めに見たこと: CI は緑（`28881fd`）、未 push は無い、Lab の `feedback/open/` は F0018 だけ。r53 で揃えた文法は手引きどおりに一度で書かれ、断り 0。いちばん重い指摘は「文より弱い check に ✓ が付いた」「`last(studio before 復帰)` が起動でない行を指した」（どちらも、走りの始まりの行を言う手段が文言しか無かったため）。
  - **入れたもの**: (1) **`runStart(時刻 gap G)`・`runEnd(…)`**: その行が走りの最初・最後か。`runs` と同じ引数、同じ行で切る。(2) **`gap usual`**（`runs`・`runStart`・`runEnd`）: 対の `gap … over usual`・overview の沈黙と同じ境。§11.278 の見送りを取り消した（新しい集計は要らなかった）。(3) **`has`・`starts`・`ends`・`line has` は、探す文字の端の数字を「それだけの数」として探す**（隣に ASCII の英数字が無い所。`0x` の後ろは可、字の直後の数字 `Win32` は名前の一部で後ろを見ない）。問いの答えの頭の注（§11.133）は消した。(4) overview: 沈黙の下に「その間の行」の問い 1 行、沈黙の塊に `col 再開 = end.at`、互い違いの塊は `rows runs(時刻 gap usual)`（名前なし。丸めのコードは消した）。(5) 手引き: `tasks` の罠・問いの表・5 章、`write` の `has` と走りの段。例外の種類は `shape(exception(内容) ?? firstLine(内容))`（前の形は例外の行に `shape` が掛からず、パスで組が割れた）。補完と色付けに `runs`・`runStart`・`runEnd`。
  - **しなかったもの**（訳は DESIGN）: 対の行の `.end` を行として読むこと（対は元の表の列で、終わりの行がどの行かを計算が持たない: 借金の側の理由。値は `col 再開 = end.at` で 1 行）、`kind(内容)`（組み合わせの 2 つ目の書き方）、名前つきの走りの番号をページで隠すこと。
  - **答えが変わる本（黙って変わる）**: 端が数字の文字を `has`・`starts`・`ends` で探し、長い数字・ID・名前の途中（`14290ms`、`c429c9`、`429ms`）に当たっていた条件。`usual` という名前の値を `gap` の後ろに裸で書いていた本。Excel へは、`A has B`（列の値を探す）と端が数字の `has` が値になる。
  - **触るときの注意**: (1) 文字を探す所を足すなら `HasText`（`Contains` をじかに書かない）。`has word` は `HasWord` のまま（隣が仮名・漢字でも外す: 日本語のログで数を探すのは `has`）。(2) `runs`・`runStart`・`runEnd` は `ExprParser.Runs` の 1 か所で `prev`／`next`・`cumsum`・`median`・`count` に読み替える。窓の語を足したら `BookParser.Windows` にも（ピボットの `where` と鍵が中へ入る）。(3) overview の沈黙の境を変えたら、`Runs` の `gap usual` の式と `BookParser.Pair` の `long_` も同じに（3 か所が同じ境: 20 倍・1 分・20 行）。
  - **確かめたこと**: 全テスト 1,962 件が Release と Debug で通った（最後の形で。`FiftyFourthTimeTests` 2 件、`TwentySecondTimeTests` の数字の探し方 26 通り、overview の 2 件を直した）。`ScalingProbeTests` のいつもの回（4,000 行）に 2 行足して通った（`gap usual`、`runStart`・`runEnd`）。**実物のログ（`F:\tmp\Logs`）で r54 の本を新しい書き方に直して CLI で通した**（Debug、6 秒）: `rows runs(時刻 gap usual)` の稼働は 2 行（overview の沈黙 1 回と同じ境）、check を `any(全体 where … and runStart(時刻 gap 10min by 元) before this.開始 within 窓)` に強めても ✓、`mark Studio再起動 = last(studio where runStart(時刻 gap 10min) before 復帰)` は文言なしで「Studio version」の行、`has "429"` は 250 行 → 11 行（`has word "429"` と同じ）。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: 読み替えと文字の探し方だけ。**次は 295 から**のまま）、VS Code の画面（色付けの 3 語、補完の窓）、`Check-Xlsx`（回していない。`has` の式が値になる向きだけの変更で、見本の `has`・`starts`・`ends` 4 か所はどれも端が数字でない文字: 式は前と同じ）、静かな窓での速さ（`gap usual` は群ごとの中央値 1 回。`HasText` は端が数字でなければ前と同じ 1 回の `Contains`）。**続けて確かめた（同じセッション）**: `npm run build`・`npm run unit`（14 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った。MCP は `soro-dev`（作り直した Debug）で、直した r54 の本に check 3 つを `edits` で足して通した（`runStart(時刻 gap usual by 元)` の主張、`has "429"` の数 = `has word "429"` の数、`runEnd` の数 = 沈黙の数。3 つとも成り立つ）。`tasks:logs` は新しい文面で返る。登録してある MCP サーバー（`soro`）を作り直して入れ直すまで、AI には古い手引き・古い `has`: **入れ直す前は `has "429"` が長い数字の中にも当たり、入れ直した後は当たらない**。Lab の `trials/README.md` に r54 の行を足した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **次の候補**: 新しい試用（r55）で `runStart`・`gap usual` が手引きどおりに書かれるか、`has` で数を探して `has word` を書かなくなるか。拡張を入れた VS Code での通し。同僚に渡すひな形の本（Soro-Lab か社内に）。手引きの長さ（`write` は上限の際: この回も 2 度越え、古い例 `count(稼働 where 開始 <= this.時刻 …)` を `any(稼働 at this.時刻)` に替えて収めた）。
- **2026-12-17、その次のセッション: 55 回目の試用（Lab の `trials/r55_20261217`、DESIGN §11.281）**。始めに見たこと: CI は緑（`1340211`）、未 push は無い、Lab の `feedback/open/` は F0018 だけ。r54 の宿題（`gap usual`・`runStart`）は本に書かれたが、`runStart` は check で 1 度書き忘れられ、弱い主張に ✓ が付いた（r54 と同じ誤り、2 回続けて）。
  - **入れたもの**: (1) **`after ROW to next`**（対の行が終わってから次が始まるまで。`during ROW` と合わせて `during ROW to next`。終わらなかった行には無い）。(2) **SR282**（情報）: 対・ピボットの行の端の近くに何かある、という成り立つ主張で、相手の行が窓より普段から密に書かれているとき（「どの行でも成り立つ。始まりを言うなら `runStart`」）。本の check とページの `{{ check }}`。文は読まず、相手の行の間隔の中央値で見分ける（`runStart` を書いた主張・文言で名指した主張は、行が疎なので出ない）。(3) **SR283**（情報）: ページが同じ表に同じ条件を 2 度以上書き出したとき、条件の列（`col NAME = 条件`）を言う。ピボットと compare には言わない。(4) **問いの終わりの `as 名前`**: 答えの終わりのピボットの名前。名前なしの `runs(…)` の鍵は、答えのピボットでも名前なし。
  - **しなかったもの**（訳は DESIGN）: `let`（条件に名前を付ける書き方が `col`・`table … from`・`mark` と 3 つある: 4 つ目になる）、フェンスなしのページ（文章の書き方が 2 つになるか、終わりの印が無くなる）、`start of …` のような走りの端の名詞、`{{ TABLE count where … }}`、名前なしの走りの番号。
  - **触るときの注意**: 時の節の後ろに語を足すなら `ExprParser.InTime` で今ある条件に読み替える（`after ROW to next` は `after ROW and during ROW to next`）。SR283 の条件は字で切り出す（`has all (…)` は式の木の位置が書かれた場所と合わない）。ページの `{{ check }}` の所見（SR264・SR275・SR282）は、ページを組み立てた後の `QuoteFindings()` に出る（テストは `CsvExport.Page` を先に呼ぶ）。
  - **変わること**: 読めなくなる本・答えが変わる本は無い。所見 2 つ（情報）が増える。r55 の本（記録）には SR283 が 2 件出る。
  - **手引き**: `tasks`（`after ROW to next` の段を書き直し、`runStart` の段に SR282、「条件は列」の段に SR283、問いの順の段に `as NAME`）、`write` は 3.8 の表の 1 行（**上限の際: 64,005 字で 1 度落ち、縮めた**）。FEATURES と CHANGELOG（0.3.1 の節）。
  - **確かめたこと**: 全テスト 1,966 件が Release と Debug で通った（最後の形で。`FiftyFifthTimeTests` 4 件）。実物のログ（`F:\tmp\Logs`、r55 の本）で CLI（Release）: `実行中`・`完了後` の 2 列で 11-12 と 11-13 の行が分かれる、`runStart` を外した check に SR282（相手の行は普段 932ms おき）・書いた本には出ない、`as 走り` のピボットを貼って読める、SR283 が 2 件。`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。MCP は `soro-dev`（作り直した Debug）で、問いの `after … to next` の列・`as 走り`・`soro_readBook` の所見 3 件を見た。Lab の `trials/README.md` に r55 の行を足した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: 読み替え、check の中で尋ねる集計 2 つ、ページの字の見分け、問いの語。**次は 295 から**のまま）、e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない。`after ROW to next` の列は時の節なので Excel へは値）、静かな窓での速さ（SR282 は形が合う check ごとに相手の表の `median`・`count` を 1 度ずつ: 実物で check 全体の時間は変わらず 6 秒）、VS Code の画面。登録してある MCP サーバー（`soro`）を作り直して入れ直すまで、AI には `after ROW to next`・`as NAME` も新しい手引きも見えない（古い版では `after this to next` は読めない）。
  - **次の候補**: 新しい試用（r56）で、`after this to next` が書かれるか、SR282・SR283 が読まれて直されるか（出すぎないか）。拡張を入れた VS Code での通し。同僚に渡すひな形の本（Soro-Lab か社内に）。手引きの長さ。
  - **同じセッションの続き（DESIGN §11.282）: 手引き `write` の時の節と走りを `write:logs` へ移した**。新しい節 3.11（3.8 の表の 6 行と 4 章の「Runs」の段を移しただけ。文は変えていない）を `BookTools.OfLogs` に足した。**`write` は約 60,300 字になり、上限（64,000 字）まで 3,700 字ほど空いた**: 毎回の「越えたので文を削る」はしばらく要らない。次に当たったら、文を削る前に、ログだけが使う段が 4 章に残っていないかを見る。`write:logs` は 2.3 万字ほど。全テスト 1,966 件が Debug で通った。Release は 1,965 件が通り、**1 件 `CsvStoreShapeTests.What_is_not_saved_is_kept_as_the_changes_alone_and_put_back_onto_the_file` が 1 度落ちた**（手引きとは関係のないテスト。単独で回し直すと通った。落ちた文面は取っていない: §11.226 で 1 度落ちたのと同じ、一時ファイルを数えるテスト。訳は追っていない）。
  - **`CsvStoreShapeTests` の 1 度落ちたテストを直した**（同じセッション）。一時フォルダの `soro-restored-<このプロセス>-*.csv` の数を、開く前後で比べていた。その名前のファイルは、**同じプロセスの別のクラスのテストの保存**（`CsvStore.Save` が脇に書く小さなファイル）も一瞬作るので、並んで走ると数が変わる（§11.226 で直したのは「別のプロセス」の分だけだった）。数えるのをやめ、ストアに聞く（`CsvStore.CopyReadFrom`: 内部の口）。同じクラスのもう 1 つのテストの同じ数え方も直した。**落ちた文面は取っていない**: この訳はコードからの見立てで、落ちた所（320 行目の数の比べ）と合う、まで。
  - **同僚に渡すひな形の本を Soro-Lab の `kits/support-uipath/` に作った**（`uipath.soro`: 読み方の共通の本、`case-template.soro`: `use` とフォルダとページだけ、`README.md`。Lab の commit はしていない）。開発機のログで所見 0 件、ページを Markdown に書き出せた。
  - **その途中で見つけて直した、最優先の筋のこと（DESIGN §11.283。利用者に形を見せて「お勧めの形で」）: ファイルが無い表は 0 行の表、無くてよい表は `table 名前? from …`**。共通の本を `use` する形では、お客様のログに種類が 1 つ欠けているだけで誤りが連なっていた（Oidc.log だけのフォルダで、欠けた表ごとに SR222、その列を読む式ごとに SR201・SR205・SR233。`format` を書いた表でも列が 1 つも無かった）。**決まり**: (1) ファイルが 1 つも無い表は、その表の行が名付ける列（`format`・`pattern`・`names`、式の無い `col`）を持つ 0 行の表。(2) 表の名前の後ろに `?` があれば、無くても何も言わない。`?` が無ければ今までどおり SR222 の誤り（打ち間違いを黙って 0 行にしない）で、表ごとに 1 度だけ。JSON の行・CSV の表は、本が読む列を `col jobId : text` と書いておく。`TableDecl.MayBeAbsent`、`Workbook.WithoutFiles`（`Workbook.Csv.cs`）。手引き（`write` の 3.1 に 3 行、`tasks` に 2 行）、`docs/SUPPORT_LOGS.md` と日本語版（5 章）、FEATURES、CHANGELOG。**ひな形の本**（Lab の `kits/support-uipath/`）は 6 つの表に `?` を付け、実行ログの列 5 つを宣言した: Oidc.log だけのフォルダでも、全部あるフォルダでも所見 0 件。全テスト 1,970 件が Release と Debug で通った（`AbsentFilesTests` 4 件）。ランダム編集 295〜300（Release、81 件 × 6 回 × 24 手 = 486 回、19 分）は全部一致。**次は 301 から**。`npm run build`・`npm run unit`（14 件）、e2e（`-Build`）は全部通った。**見ていないもの**: VS Code の画面（`?` の色と補完、0 行の表のタブ）、xlsx のシートの表、`Check-Xlsx`（回していない: 書き出しの式は触っていない）。この後、MCP サーバー（`soro`）をこの版で配置し直した。
  - **続けて見つけた前からの不具合（同じ §11.283 の決まり 3）: 0 行の表には時刻の列が無く、`after`・`before`・`around` が SR216 の誤りだった**。時刻の列は最初の行のセルを読んで見つけていた（`TimeColumn`）。ファイルが無い表だけでなく、**条件が 1 行も残さなかった表**（`table 致命 from svc` ＋ `where 重さ = "Fatal"`）もそうで、「その後に致命の行は無い」の check が、致命の行が無い日に誤りになった（出した版にもある。直す前のコードで新しいテストが SR216 を 3 つ言うのを見た）。0 行のときは書かれたものから決める（`Workbook.TimeSaid`: 時刻と型づけた列、`format` の `{名前:datetime}`・`{名前:time}`、元の表の時刻の列と同じ名前の列）。**触るときの注意**: 表の何かを「最初の行のセルを読んで」決めている所は、0 行のとき何になるかを見る（0 行は、ログが無い問い合わせ・何も起きなかった日のふつうの形）。全テスト 1,971 件が Release と Debug で通った（`AbsentFilesTests` 5 件）。ランダム編集 301〜306（Release、486 回、20 分）は全部一致。**次は 307 から**。この版で MCP サーバー（`soro`）を配置し直した。
  - **続けて（§11.283 の決まり 4、SR284）: 無いログについての主張は、成り立っても ✓ でない**。欠けたフォルダの本をページつきで書き出す（md・html・docx・pdf、`--evidence --sources`: どれも崩れない）と、ひな形の「サービスが動いていた間に失敗は 1 行もない」が、サービスのログが無い問い合わせで ✓ になっていた。主張がなめる行の表が、どれも「ファイルが無くて 0 行」の表（とそれだけから作った表）なら言う: **ページの `{{ check }}` は警告で印は `–`**（読む人向けの書き出しでは ✓ と同じく落とす）、**本の check は情報**（`Workbook.OfNoLog`・`NoFiles`、`Workbook.NotTold`）。見つからなかった印の時刻への `around`（`途絶.後` が空）は、断らずに 0 行。`AbsentFilesTests` は 6 件。全テスト 1,972 件が Release と Debug で通った。ランダム編集は回していない（check の結果の後で表の宣言とファイルの有無を見るだけ。次は 307 からのまま）。MCP サーバーも配置し直した。**残りの「0 行のふつうの形」も見た（同じセッション）**: xlsx のシート・`widths`・CSV の表（`?` つきでファイルなし）は、書かれた列を持つ 0 行の表になり、ピボット・表から作った表・図・`total` もそのまま通る（CLI で見た）。プレビューは試験台で見た（`AbsentFilesTests.The_preview_has_the_tables_of_no_file_with_their_columns` が `SORO_CHART_OUT` に `absent-book.json` を書く → `book-harness.html?book=data/absent-book.json`）: 0 行の表のタブ（件数 0）と列、SR284 の警告、ページの `–` が出る。`?` なしで見つからない表の元の所が「from nothing」だったのを「… (no file)」に。全テスト 1,973 件が Release と Debug で通った。**気づき（直していない）**: 0 行の図は、プレビューでも絵でも、題だけの空の枠（「行が無い」とは言わない）。上の「allHold」は、`–` の主張があっても「全部成り立つ」のまま（数え方は変えていない）。キーで名指した行（`売上["A-1"].金額`）は、ファイルが無い表でも SR310（その行が無い）の誤り: 行を名指す式は、そのログがある問い合わせの本に書く。**触るときの注意**: 主張の「なめる表」は、集計の第 1 の表だけ（条件の中の表は数えない）: `OfNoLog` の `Of`。check の結果に関わる所見を足すなら、`Workbook.Check` と `QuotedText` の 2 か所（`Vacuous`・`AnyRowDoes`・`OfNoLog` が並んでいる）。
  - **登録してある MCP サーバー（`soro`）を新しい版で配置した**（`tools/Deploy-Mcp.ps1`、2026-12-17。利用者が `/mcp` で soro をつなぎ直した後、古い版のままだったので）。配置の後にもう一度つなぎ直すと、`after ROW to next`・`as NAME`・SR282・SR283・新しい手引きが AI に見える。

- **2026-12-17、その次のセッション: 文法の見直し（試用なしの回。DESIGN §11.284）**。始めに見たこと: CI は緑（`1340211` まで。未 push は 7 つ: `eaf69fb`〜`e56b2d2`）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い。利用者（5 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。手引き `write`・`write:logs` を頭から読み、パーサーで確かめて、4 つを 1 つの書き方に揃えた。
  - **決まり 1: 集計の括弧の中は「なめるもの、行について言うこと（`where`・時の節、`by`、`sort`、`last`）、コンマ、最後に取るもの」**: `percentile(c where … by 列, 95%)`（前は `percentile(c, 95% where …)`）、`all(T where … by 列, 条件)`（前は条件が `by` の前）、`largest(T where … by 列, 列)`（`by` つきは前は読めなかった）。節の無い形は同じ字。
  - **決まり 2: 表の行を列で選ぶのは `smallest`・`largest` だけ**。行の `first(表 … sort 列)`・`last(…)` は SR216 で断る（`Workbook.RowBySort`、`CallExpr.Extreme`）。列の値の `last(版 sort 時刻)` は残る。
  - **決まり 3: `around` は集計の中でも `before 長さ after 長さ`**（`count(T around this.時刻 before 2s after 5min)`。片方だけも可、両端を含む）。`CallExpr("around", [時, 前, 後])`、`MomentOf` は `(Moment, Within, Back)`。
  - **決まり 4: `asc` はどこでも断る**（表・ピボットの `sort`、問いの `sort`、`rank`。集計の `first`・`last` は前から断っていた）。`ExprParser.NoAsc`。
  - 表の `where` の終わりの `around` は「unexpected」でなく、`around` の行を言う。コンマで並べた問いは、読めない 1 つをその訳で言う（前は全体について「unexpected ','」）。手引きの読めない例 `count(全体.行 where …)` を直した。
  - **読めなくなる本**: `percentile(c, 率 where/by/sort …)`、`all(T …, 条件 by 列)`、行の `first`／`last(表 … sort 列)`、`sort 列 asc`。どれも断りの文が書き方を言う。黙って答えが変わる本は無い。見本に当たる式は無い。
  - **触るときの注意**: (1) 集計にコンマの後ろの引数を足すなら、節を全部読んだ後で読み、`ExprParser.LastOfACall` に名前を足す（`by a, b, 最後` のコンマの見分け）。(2) `around` を引数の数で見分ける所は `2 or 3`（3 が `before`／`after` の形）。`MomentOf` の 3 つ目（`Back`）は `around` の下の境だけが読む: 時の境を読む速い道を足したら、`around` の枝で `Back` を使う。(3) 行の `first`・`last` を内部で組み立てて `sort` を付けるなら `Extreme = true`（付けないと SR216）。
  - **見て、変えなかったもの**は DESIGN §11.284 の終わり（場所の `at` と時の `at`、場所の引用符、`min((T where …).列)`、条件に名前を付ける 3 つの書き方、問いの `by` とピボットの `rows`、`around … before 10s after 3min` の語）。**次に文法を見直すときは、そこを先に読む**。まだ見ていない所: `BookParser`（行の文法）と `Workbook.Query`（問いの文法、正規表現で読む）をコードの側から。手引きの側からは一通り見た。
  - **確かめたこと**: 全テスト 1,977 件が Debug（名前の見張りつき）と Release で通った（最後の形で。`OneWayOfWritingTests` 4 件、既存のテストの式 13 か所を新しい書き方に）。CLI で断りの文面と `around … before … after …` の問いを見た。ランダム編集は回していない（パーサーと、時の境の読み方 1 か所。増分の作りは触っていない。**次は 307 から**のまま）。e2e・`Check-Xlsx` も回していない（拡張にも書き出しの式にも触っていない: `around` の 3 引数は今までどおり値で書く）。`ScalingProbeTests` に `around before and after` の 1 行（いつもの 4,000 行の回に入る。静かな窓では測っていない）。VS Code の補完・色付けは変えていない（`asc` は元から色が無い）。MCP は `soro-dev`（Debug）で新しい書き方と断りを通し、**登録してある MCP サーバー（`soro`）をこの版で配置し直した**（`tools/Deploy-Mcp.ps1`。つなぎ直すと、AI には新しい手引きが見え、古い書き方は断られる）。

- **2026-12-17、その次のセッション: 文法の見直しの続き、行の文法をコードの側から（試用なしの回。DESIGN §11.285）**。始めに見たこと: CI は緑（`1340211` の後の 2 回も成功。未 push は 9 つ: `eaf69fb`〜`a912351`）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い。利用者（6 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。§11.284 が残した `BookParser`（行の言葉の枝を全部）と `Workbook.Query`（問いの部品の切り分け）を読み、4 つを 1 つの書き方に揃えた。
  - **決まり 1: 始まるものはどこでも `start`**。節で書かれたログの `begin "…"` を `start "…"` に（対の `start`、走りの `runStart` と同じ語）。ファイルを読む表の下の `start`・`end` は節の行、対の下では行の条件。中の印 `"\tbegin"` も `"\tstart"`。下書き（`Inspector`）・補完・色付け・手引き・テストを一緒に直した。
  - **決まり 2: 行が言う文字は引用符の中**。図の `title`・`xlabel`・`ylabel` は引用符つきだけ（裸も読んでいた）。**`folder` も引用符つきだけ**（名前なしは裸でも読み、引用符を忘れた `folder logs C:/logs` が 1 つのフォルダ名になっていた）。`book`・`note`・`test` は行の終わりまでが文のまま。裸で書けるのはファイルの名前と場所（`from items.csv`、`mark at Robot.log:120`）。
  - **決まり 3: 単位は数のすぐ後ろ**。`bins 0.05 s` だけ空白を読んでいた → `bins 0.05s`（SR233 の文面も）。
  - **読めなくなる本**: 節の `begin "…"`、裸の `title`・`xlabel`・`ylabel`、裸の `folder`、`bins 0.05 s`。断りの文が今の書き方を言う（`begin` は「unknown keyword」の一覧で `start` が見える）。黙って答えが変わる本は無い。見本に当たる行は無い。Soro-Lab の `trials/` の古い本（節のログの回: r28〜r35 あたり）と `kits/` に `begin` があれば、Lab のセッションが直す（記録は直さない）。
  - **触るときの注意**: 行が文字を取る言葉を足すなら引用符つきだけで読む（外せたら外す、の形にしない）。数と単位を取る行の言葉は、単位を数のすぐ後ろで読む。ファイルを読む表の下の `start`・`end` と対の下の `start`・`end` は `Child` の別の枝: 対の枝が先にあり、表の枝は `SourceFile != null` で通す（`BookParser.Child` の「belongs under pair」の条件）。
  - **見て、変えなかったもの**は DESIGN §11.285 の終わり（`in` の 3 つの意味、対の `gap … over` と走りの `gap`、問いの `marked 5` と `context 25`、頭の `lines`、名前つき check に `=` が無いこと、ラベルの前後、fit の `.at(X)` と行の `.at`、関数の綴り）。**次に文法を見直すときは、§11.284 と §11.285 の「見て、変えなかったもの」を先に読む**。これで手引きの側（§11.284）と行の文法（§11.285）は一通り見た。まだ頭から読んでいない所: 問いの文法の残り（`Workbook.Query` の `Showing`・`Kept`・`overview`、ページの `{{ }}` の読み方 `QuotedText`）、`format` の中の文法（`PatternRows.FromFormat`）、scenario・test の行（`ValueSet`・`RowsSet`・`SolveCondition`）。
  - **確かめたこと**: 全テスト 1,980 件が Debug（名前の見張りつき）と Release で通った（最後の形で。`OneWayOfWritingTests` に 1 件、`ChartPlacesTests` に 2 行、`ChartHistTests`・`LogReadingTests` に 1 行ずつ）。`npm run build`・`npm run unit`、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った（最後の形で。表の言葉の補完の順の手順を直した: `begin` が消え、頭の 4 つは ```` ```md ````・`around`・`check`・`col`）。`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。
  - **見ていないもの**: ランダム編集（パーサーの言葉と中の印の名前だけで、増分の作りは触っていない。**次は 307 から**のまま）、`Check-Xlsx`（書き出しの式は触っていない）、VS Code の画面（節の `start` の色: 色付けの正規表現には前から `start` がある。補完の窓）、実物の節のログ（setupapi）での `soro_inspectFile` の下書き（テストの下書きは `start` を書く）。

- **2026-12-17、その次のセッション: 文法の見直しの残り（試用なしの回。DESIGN §11.286）**。始めに見たこと: CI は緑（最後の 2 回とも成功。未 push は 10: `eaf69fb`〜`dd85dbd`）、Lab の `feedback/open/` は F0018 だけ、新しい試用は無い。利用者（7 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。§11.285 が「まだ頭から読んでいない所」と残した 4 つ（scenario・test・solve の行、問いの文法の残り、ページの `{{ }}`、`format` の中）を読み、4 つを揃えた。
  - **決まり 1: scenario・test・solve の下も、どの行も言葉で始まる 1 行**。`given 売上 = 1200万円`（scenario でも test でも同じ行。scenario の値は言葉なしだった）、`given 表 show 列, 列` と下の `- a, b`、`expect 条件`、`subject to 条件`。頭だけの `given`・`expect`・`subject to`＋字下げした行は断り、その行の書き方を言う（`Write: given 売上 = 1円`）。
  - **決まり 2: `expect` はどんな条件でも**（check と同じ。`expect 判定 = "合格"`、`expect all(明細, 金額 > 0円)`）。2 つの数は今までどおり 1,000 万分の 1 の幅で比べるが、`<`・`>`・`!=` は書かれたとおり（前は `<` を `<=` と読み、等しくても通った）。
  - **決まり 3: ページが本の check を言うのは名前だけ**（`{{ check 終わる }}`）。`{{ check "ラベル" }}` は断り、名前（無ければ付け方）を言う。
  - **決まり 4: 時刻の書かれ方は、どこでも `datetime` の後ろ**。ファイルの列の型でも `col 日時 : datetime "M/d/yyyy h:mm:ss tt"`・`col 日 : date "dd.MM.yyyy"`（列そのものが時刻・日付になる。2 つ目の列を作らない）、`format`・`pattern` でも `{時刻:datetime unixms}`・`unix`。`soro_inspectFile`・`soro inspect` は、そう書かれた CSV の列を言い、下書きにその型を書く（`Inspector.WrittenWay`）。プレビューからの入力は列の書き方に揃える（`GridEditor.Normalize`）。
  - **読めなくなる本**: 言葉なしの scenario の行、頭だけの `given`・`expect`・`subject to` とその下の行、`{{ check "ラベル" }}`。断りの文が今の書き方を言う。**黙って答えが変わる本**: `expect A < B`・`A > B` で両辺が等しいもの（通っていた → 落ちる）。見本（`samples/scenarios/profit.soro`・`work.soro`、`samples/solve/plan.soro`）は書き直した（`work.soro` は利用者の未コミットの変更がある本: コミットには、HEAD の版の書き方の行だけを直したものを入れ（`git hash-object -w` と `git update-index --cacheinfo`）、利用者の変更は作業ツリーにそのまま残した。作業ツリーの版も新しい書き方）。Soro-Lab の `kits/` に当たる行は無かった（`trials/` の古い本は記録なので直さない）。
  - **触るときの注意**（DESIGN §11.286 にも）: scenario・test・solve の下に行を足すなら言葉で始まる 1 行（頭＋字下げを足さない）。scenario と test が同じに読む行は `BookParser.Given`。`Expectation` は比べ方を書かれたとおり持つ（`SolveCondition` は `<` を `<=` に直す: solve だけ）。時刻の書かれ方を取る所を足すなら、書式と `unix`・`unixms` の両方（読むのは `PatternRows.Stamped` と `Workbook.FromUnix`）。書式つきの列はゾーンの見張り（`Zoned`）に掛けていない: 書式が `zzz` を持ち本が `zone` を言うときだけ、その時計に移す。
  - **見て、変えなかったもの**は DESIGN §11.286 の終わり（問いの `show`・`where` の順、問いの `col` と `show 名前 = 式`、問いの `show` にパターンを入れないこと、`{{ check … show }}`、`format` の波括弧、問いの `lines`・`context`、複数の元の表の `col` の下の `db = 日時`）。**次に文法を見直すときは、§11.284・§11.285・§11.286 の「見て、変えなかったもの」を先に読む**。これで、手引きの側（§11.284）、行の文法（§11.285）、残りの 4 か所（§11.286）を一通り見た。残る候補は、複数の元の表の `col` の下の言葉なしの行（`db = 日時`）だけ。
  - **確かめたこと**: 全テスト 2,000 件が Debug（名前の見張りつき）と Release で通った（最後の形で）。`npm run build`・`npm run unit`（14 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った（e2e の後に変えたのは、断りの文面 2 つとテストだけ）。`Check-Xlsx`: 書式つきの時刻の列を持つ試しの本（9 個）、`samples/scenarios/profit.soro`（5 個）、`samples/solve/plan.soro`（7 個）が一致。`soro check "samples/**/*.soro"` に読めない本は無い。MCP は `soro-dev`（作り直した Debug）で、古い書き方の本の断り 8 つ（どれも書き方を言う）と、新しい書き方の本（`expect` の文字の比較、`<`、ページの check、書式つきの列）を通した。`soro inspect` は、イベント ビューアーの形の作り物の CSV（`Date and Time` の列が `12/17/2026 9:05:00 AM`）に `col Date_and_Time from "Date and Time" : datetime "M/d/yyyy h:mm:ss tt"` を下書きし、その本で `after`・ピボット・check が通った（CLI）。
  - **ランダム編集の深い回 307〜312**（Release、81 件 × 6 回 × 24 手 = 486 回、19 分。コミット `d0927c5` の形で）は全部一致。**次は 313 から**。増分の作りには触っていないが、scenario・test のパーサーの枝と見本の本を変えたので回した。
  - **見ていないもの**: VS Code の画面（scenario・test の下の補完の窓。色は `given`・`expect`・`subject to` とも前から付く）、イベント ビューアーが書き出す**実物**の CSV（作り物で見た）、`soro_editRows` で書式つきの列に書くこと、速さ（書式つきの列はセルごとに `Stamped` 1 回: 大きな CSV で測っていない。ふつうの列の道は `type.Written` の null を見るだけ）、macOS・Linux。手引き `write` は上限のテストを通った（型の文に 1 文足した）。
  - **試して、入れなかったもの**: 問いの `show` にパターン（`B*`）: 問いの `show` は式を取り、`単価*数量` が積なので、同じ字が場所で別の意味になる。
  - **コミットは `d0927c5`**（push していない）。**登録してある MCP サーバー（`soro`）をこの版で配置し直した**（`tools/Deploy-Mcp.ps1`。つなぎ直すと、AI には新しい手引きが見え、古い書き方は断られる: 言葉なしの scenario の行、頭だけの `given`・`expect`・`subject to`、`{{ check "ラベル" }}`）。VSIX は作り直していない（入れてある拡張の補完は、古い形のひな形を出す。色付けは変わらない）。
  - **次の候補**: 新しい試用（r56）で、`after this to next`・SR282・SR283（§11.281 の宿題）と、今回の `given`・`expect`・名前の check が手引きどおりに書かれるか。実物のイベント ビューアーの CSV を `soro inspect` → `soro new` で通す（§11.274 の残り。今回の型の書き方が効く所）。複数の元の表の `col` の下の言葉なしの行（`db = 日時`）を見直すか。手引きの長さ。

- **同じセッションの続き（利用者:「`db = 日時` を見直して」。DESIGN §11.287）: 元ごとの式の行は `of` で始まる**。複数の元の表の `col` の下は `of db = 日時`・`of robot, oidc = 本文 ?? 内容`（前は元の名前で始まる `db = 日時`）。訳: 言葉で始まらない行が本の中でここだけになっていた、読み分けが字下げの深さと「頭の語が元の名前か」に頼っていた（元の名前が `note` だと列の注とも読めた）。`of` はピボットの列の `… of robot` と同じ意味の語。古い形は断って行を言う（`Write: of db = 日時`）。**これで本の行は、表の行（`- a, b`）と文章のほかは、どれも言葉で始まる**。
  - **一緒に直したもの**: 下書き（`Inspector` の `table 全体`）、所見の文面（`of db = 式: …`）、SR205 の案の文、脚注（`Workbook.Sources`）、Ctrl+クリック（`Server.Editor`）、改名の名前の拾い方（`GridEditor`）、色付け（行の頭の `of`）、手引き・FEATURES・README 2 つ・`docs/SUPPORT_LOGS.md` と日本語版、見本 `samples/logs/timeline.soro`・`samples/tour/logs/incident.soro`、**Soro-Lab の `kits/support-uipath/uipath.soro`（3 行。Lab の commit はしていない）**。
  - **読めなくなる本**: 元の名前で始まる行を持つ本（Lab の `trials/` の古い本は記録なので直していない）。黙って答えが変わる本は無い。
  - **触るときの注意**: `col` の下に行を足すなら言葉で始める。行の種類を字下げの深さや「頭の語が本の中の名前か」で見分けない。元ごとの行を字で探す所は `GridEditor`（改名）と `Server.Editor`（Ctrl+クリック）の 2 つで、`^\s+of\s+` の正規表現: パーサーの形を変えたら両方を直す。
  - **確かめたこと**: 全テスト 2,001 件が Debug（名前の見張りつき）と Release で通った（最後の形で。`OneWayOfWritingTests` に 1 件: `note` という名前の元、古い形の断り、無い元、2 度言う元）。`npm run build`・`npm run unit`（14 件）、e2e（`-Build`）は全部通った。見本 2 冊と Lab のひな形は CLI の `soro check` で読めた（ひな形は単独では `folder logs` が無いと言うだけ: `use` される本）。テストの本は、1 行の文字列は正規表現で、複数行のものは行の範囲を決めて書き換えた。
  - **見ていないもの**: VS Code の画面（`of` の色、`col` の下での補完: 元の名前は前から補完に出ない）、拡張を入れ直すまで色は付かない。ランダム編集の深い回は回していない（パーサーの枝 1 つ。合成の本と見本の行は新しい形で、いつものテストの中の回は通った。**次は 313 から**のまま）。`Check-Xlsx` も回していない（式は変わらない）。この版で MCP サーバー（`soro`）を配置し直した。

- **2026-12-17、その次のセッション: 56 回目の試用（Lab の `trials/r56_20261217`、DESIGN §11.288）と、古い書き方だけの断りの除去**。始めに見たこと: CI は緑、未 push は 14（`eaf69fb`〜`73ae5a1`）、Lab の `feedback/open/` は F0018 だけ。利用者（8 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。**古い文法に固有のエラーがあれば除去して**」。r56 は「速く、間違えにくかった」（断り 1、check 3 つ ✓、所見 0）。提案 A〜I を 1 つずつ決めた（表は DESIGN）。
  - **決まり 1: セルが空かどうかは `A is empty`・`A is not empty`。`= empty`・`!= empty` は断る**（`is` の書き方を、書かれた式の字で言う: `終了 is empty`）。`empty` は値のまま（`if(…, empty, …)`、`?? `、`col 種 = empty`）。パーサーが今までと同じ木に読むので、評価器・速い道・Excel は変えていない。中で組み立てる式（対の `gap`、compare の `same … within`）、下書き、overview の塊、`PivotEditor` の式と読み戻しの正規表現、所見の文面、補完の説明、色付け（`is`）、手引き、見本、テストの式（65 ファイル）を一緒に直した。
  - **決まり 2: ページは本のどこに書いても最初のタブ**（ページ同士は書いた順、その後ろに表と図）。プレビュー（grid.js の `tabsOf`）と Excel のシートの順。`PageAdvice` は「ページがまだ無い」だけを言う（「表の後ろにある、先頭へ移せ」は消した。r56 が言われたのは、行の集まりの印 4 つを表と数えた言い違いだった）。
  - **決まり 3: 誰も呼ばれていない名前に、近い名前を言う**（`unknown name 'levle': did you mean 'level'?`。`Workbook.Meant`・`MeantOf`）。知らない名前、表に無い列、ページの `{{ check 名前 }}`（`the book has no check named …`）、余白の `count(ジョフ)`（前は SR212「count has no table here」だけ。近い表の名前があるときだけ SR201 に）。
  - **消した、古い書き方だけの断り**: 元の名前で始まる元ごとの式の行（「Write: of …」）、scenario の言葉なしの行（「Write: given …」）、test・solve の頭だけの言葉の下の行と覚え `TestDecl.Alone`・`SolveDecl.Alone`、`format` の `{…:zone}`。どれも今は「知らない言葉・知らない型」として読まれる。**線引きを引き直した**（利用者:「残した断りの線引きを直して」）: さらに、ページの `{{ check "ラベル" }}`（ラベルから check を探して名前を言う枝）と、表の下の `mark 条件` を新しい形に写して言う枝を消した。**消すのは、古い形を見分けるためだけにある枝。残すのは 3 種類だけ**: (a) 今の文法の決まりとして要る断り（無ければ 2 通りに書ける・黙って別の意味になる: `= empty`、行の `first(表 … sort 列)`、SR281、SR206・SR207、`percentile(c, 95% where …)`）、(b) 他の言語の書き方への案内（`asc`、`first(… sort 列 desc)`、`is null`、`else =`）、(c) 構文上どのみち出る断りの文面（裸のリストの `has (…)`、裸の `title`・`folder`、`bins 0.05 s`）。見分け方は DESIGN §11.288 の「線引き」: **文法を置き換えるとき、古い形を新しい形に写して言う枝（「Write: …」）を足さない**。
  - **小さな直し**: SR270 が 3 つの道を番号で言う、`first(… sort 列 desc)` の断りが `last(TABLE where …)` も言う、問いの名前なしの `runs(…)` の見出しは `run`（答えのピボットの既定の名前も `…_run`）、名前なしの鍵 `_2` を「not shown」・プレビューの隠れた列の一覧・元の表の「(for pivot …)」から外し、ピボットの行の `key` は式で言う（`GridEditor.Unnamed`・`NoName`）。手引き `tasks` に §11.287 の直し忘れが 1 つあった（`web = …` → `of web = …`）。
  - **しなかったもの**（訳は DESIGN）: `latest`・`earliest`（`largest(表, 時刻)` の 2 つ目）、名前つきの条件 `when`（4 つ目の書き方）、`startOf(…)` と SR282 の境の緩め（r54〜r56 と 3 回続いた「`runStart` なしの主張に ✓」。**次に来たら**、強めた主張を check の中で計算して結果の食い違いで言う形を考える: §11.288 の G）、対の `start.列`。
  - **読めなくなる本**: `= empty`・`!= empty` を書いた本の全部（断りが書き方を言う）。黙って答えが変わる本は無い。見本（`samples/orders`・`samples/support/reading.soro`）と Soro-Lab の `kits/support-uipath/`（4 行。Lab の commit はしていない）は直した。Lab の `trials/` の本は記録なので直していない。
  - **触るときの注意**: (1) 式を字で組み立てて `ExprParser.Parse` に渡す所は `is empty`（`= empty` は断られる）。木をじかに組むなら `BinaryExpr("=", x, EmptyLit)`。(2) 「名前が無い」と言う文を足すなら `Meant(名前, 候補)` を名前のすぐ後ろに。候補を読んだことの記録は、一覧を作る `ColumnNames`・`ValueNames`・`TableNames`（`MeantOf` は列の並び）: **`Meant` だけを呼んで、名前の一覧を記録しない道を作らない**（増分が古い答えを使う）。(3) タブの順を使う所を足すなら、ページが先。(4) **一括の書き換えで見落としやすいもの**: 所見が値を言う文面の `(終了 = empty)`（式でなく「その列は空」。`Workbook.Check` の SR402: 書き換えない）、C# の `uri = empty` のような変数。後読みで除くつもりの正規表現は、前の `\s*` が 0 文字に縮んで後読みをすり抜ける（今回 2 か所を戻した）。
  - **確かめたこと**: 全テスト 2,004 件が Debug（名前の見張りつき）と Release で通った（`FiftySixthTimeTests` 5 件。最後の形で）。`npm run build`・`npm run unit`（14 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った。`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。**実物のログ（`F:\tmp\Logs`）**: r56 の本は古い書き方のままだと 3 か所に `is` の書き方が言われ、3 か所を直した写しは check 3 つとページの主張 3 つが成り立ち、所見 0（CLI、Release）。ランダム編集の深い回 313〜318（Release、81 件 × 6 回 × 24 手 = 486 回、22 分）は全部一致。**次は 319 から**。
  - **見ていないもの**: VS Code の画面（ページが最初のタブに並ぶこと、`is` の色。VSIX の作り直しが要る）、`Check-Xlsx`（回していない: 式の木は同じ。シートの順だけ変わる）、MCP 経由（`soro-dev` では通していない。CLI で通した）、Excel のシートの順を実物の Excel で。
  - **コミットは `4c9573d`**（r56 の本体）と、線引きを引き直したコミット（その次の次。全テスト 2,004 件を Debug と Release で通し直した。ランダム編集と e2e は回し直していない: 消したのは断りの枝 2 つと文面）。push していない。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）。`/mcp` でつなぎ直すと、AI には新しい手引きが見え、`= empty`・`!= empty` は断られる。
  - **次の候補**: 新しい試用（r57）で、`is empty` が手引きどおりに書かれるか、ページを後ろに書いても迷わないか、近い名前が読まれるか。G（上）。拡張を入れた VS Code での通し。手引きの長さ。

- **2026-12-17、その次のセッション: 57 回目の試用（Lab の `trials/r57_20261217`、DESIGN §11.289）**。始めに見たこと: CI は緑、未 push は 17（`eaf69fb`〜`3e979a0`）、Lab の `feedback/open/` は F0018 だけ。利用者（9 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。古い文法に固有のエラーがあれば除去して」。r57 は断り 1（同じ道に別の回の本）、SR282・SR268 が書いた直後に誤りを止めた。提案 A〜F とつまずき 5 つを 1 つずつ決めた（表は DESIGN）。
  - **決まり 1: 対が付けた端の名前は、その端の行**。値としては時刻（今までどおり）、点の後ろはその行の列: `終了.message`・`終了.at`・`途絶.前.at`・`途絶.後.版`。本のどこでも（対の `col`・`where`、ほかの表、印、ページ、問い、`this.終了.列`）。**`end.列` は消した**（「unknown name 'end'」。古い形を見分ける枝は足していない）。overview の沈黙の塊と Lab の `kits/support-uipath/uipath.soro` から `col 再開 = end.at` を消した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **決まり 2: 成り立つ主張の印は ✓・`✓?`（SR282: 文より弱いかもしれない）・`–`（SR275: どのデータでも成り立つ、SR284: ログが無い）**。ページ、CodeLens、報告の頭（`checks: 2 of 2 hold (1 of them ✓?: see SR282)`）。`CheckResult.Tells`。「成り立つ」の数え方は変えていない。
  - **ほか**: `soro_proposeBook` の断りが空いている道を言う（`logs-2.soro`）。手引き: 端の名前の段（`write:logs` の 3.9、`tasks` の沈黙）、`runStart` の例を `gap usual` に、長い主張は内側を列に、`during ROW to next` の段の頭、印の 3 つ。
  - **合わせて直した前からの行 × 行**: 尋ねる側の値が「無い行」（終わらなかった対の `this.終了.列`、`this.所要.seconds`）のとき `KeptByOrder` が各行に聞いていた（6.4 万行で 25 秒超 → 0.4 秒。答えは同じ）。
  - **しなかったもの**（訳は DESIGN）: B（`runStart(by 元)`: 窓は沿う列を書く。`gap` の既定は 2 通りになる）、C（行をまたぐ式: 本を行で直す道具の全部に枝が要る）、D（`.firstLine`）、E（`.phase`）、F のラベルの `{{ }}`。`{{ ピボット top 5 }}` は前から書ける。沈黙の行から `途絶.at`・`途絶.時刻` を隠すこと（対の表は「始まりの行の表」の 1 つの作り）。
  - **読めなくなる本**: `end.列` を書いた本。黙って変わるのは、SR282・SR275 が出ている主張の印（✓ → `✓?`・`–`）だけ。見本（`samples/`）に当たる行は無い。
  - **触るときの注意**（DESIGN §11.289 にも）: (1) 点の後ろを読む輪は `Member(v, 名前, ref from)`、`from` は最初の列のセル（`ReadAt`）。(2) 本に書かれた `端の名前.列` は `BookParser.Pair` が本の全部の字から拾って元の表の列（`ColDecl.OfEndRow`）にする。問いの分は `Workbook.EndRow` が行をたどる。**対が元の表に足す列の決まりを変えたら `EndRow` も同じに**。(3) `OfEndRow` の列の誤りは読んだセルが言う（列の所見は飛ばす）。(4) 主張の印は `CheckResult.Tells`・`Workbook.Doubted`・`NotTold`。印を落とす所は `Embedded` の `Put`。
  - **試して、やめたもの**: 問いからの `端の名前.列` を、その場で組んだ式（`next(if(終わる, 列, empty) where … by …)`）で読むこと。窓の一般の道は尋ねるたびに表をなめる（1.6 万行 3 秒、6.4 万行 25 秒超）。**その場で組んだ式に窓を入れない**。
  - **確かめたこと**: 全テスト 2,005 件が Debug（名前の見張りつき）で通った（最後の形で。`PairTests` に 1 件、`FiftyFifthTimeTests`・`FortyNinthTimeTests` に印の行）。Release でも 2,005 件。ランダム編集の深い回 319〜324（Release、81 件 × 6 回 × 24 手 = 486 回、23 分: 合成の本が長くなった分）は全部一致。**次は 325 から**（回したのは、熱い道の見分けの順を入れ替える前の形。入れ替えは `Member` の中の 2 つの条件の順だけで、その後の全テストは Debug・Release とも通した）。`ScalingProbeTests` に 3 行（Release、**静かな窓ではない**: 1.6 万 → 6.4 万行で 3.1 倍・4.0 倍・2.1 倍。ランダム編集の合成の本にも 3 列: `spanEnded`・`endId`・`beganQty`。**合成の本はその分長い**）。実物のログ（`F:\tmp\Logs`、r57 の本を新しい書き方にした写し、CLI・Release）: check 2 つと主張 3 つが成り立ち、`途絶.後.at` は `Robot.log:69883`（r57 が `col 再開` で読んだ行）、`runStart` を外した写しに SR282 と `(1 of them ✓?: see SR282)`。
  - **見ていないもの**: `Check-Xlsx`（書き出しの式は触っていない: `終了.列` を読む列は値）、VS Code の画面（補完の窓、ページの `✓?` の見え方）、静かな窓での速さ。
  - **コミットは `4f7bc2e`**（push していない）。e2e（`npm run build`・`npm run unit` の後、`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）。`/mcp` でつなぎ直すと、AI には新しい手引きが見え、`end.列` は読めなくなる。Lab の `trials/README.md` に r57 の行を足し、`kits/support-uipath/uipath.soro` を直した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **同じセッションの続き（利用者:「続けて有利な部分をやって」）**: (1) **端の名前の後ろの補完**（`終了.`・`one.ended.` で、時刻の部分に続けて、その端の行の列と `at`。`GrammarReviewTests` に 1 件）。(2) **MCP 経由**（`soro-dev`、作り直した Debug）で、実物のログの写しに `途絶.前.at`・`途絶.後.at`・`途絶.後.版`・`count(ジョブ where 終了.message has …)` を尋ねて、CLI と同じ答え（4.8 秒）。(3) **B を考え直した: 結論は同じ**。§11.288 の G（強めた主張との食い違いで言う）も、言いすぎるので作らないと決めた（訳は DESIGN §11.289 の B の下）。全テスト 2,006 件が Debug と Release で通った（最後の形で）。e2e は回し直していない（補完の枝 1 つ: 単体のテストで見た）。ランダム編集も回していない（言語サーバーの補完だけ。**次は 325 から**のまま）。この形で MCP サーバー（`soro`）を配置し直した。
  - **次の候補**: 新しい試用（r58）で、`途絶.後.at` が手引きどおりに書かれるか（`col 再開` を足さなくなるか）、`✓?` が読まれて直されるか。拡張を入れた VS Code での通し（補完の窓、ページの `✓?`）。手引きの長さ。

- **2026-12-17、その次のセッション: 58 回目の試用（Lab の `trials/r58_20261217`、DESIGN §11.290）**。始めに見たこと: CI は緑、作業ツリーは利用者のものだけ、Lab の `feedback/open/` は F0018 だけ。利用者（10 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。古い文法に固有のエラーがあれば除去して」。途中で:「（提案 C は）言語に依存するよね。上手に実装できるのだろうか」「**提案は、取り入れるべきかをきちんと吟味してから実装してね**」。r58 は断り 0・所見 0。提案 A〜F とつまずき 5 つを 1 つずつ決めた（表は DESIGN）。
  - **決まり: 何も終わらせない対は `end next`**（`pair 起動 from studio`・`start 開始 = 内容 starts "Studio version:"`・`end next`）。各行は同じ `by` の次が始まるまで続く（終わらなかった対の行の時 §11.275 と同じ）。r58 の提案 A（`runStart(… at 条件)`）は採らなかった: 条件の行が始まりそのもので、足りなかったのは「起動から次の起動まで」を 1 行に持つ形。`end` の無い対は今までどおり誤り（その文が `end next` も言う）。作りは `BookParser` の `end` の枝だけ: 終わりの条件が `false`、名前が `TableDecl.NoEnd`（`_0`、見せない・言わない: `GridEditor.Unnamed`）。評価器・増分には触っていない。
  - **直した不具合（提案 B）**: 下書きが `[robot-request-id={…}]?` と書く決まり（§11.170）が、同じ場所に `[]`（空）と書く行が 1 つでもあると外れていた（空のタグは数えない）。W3C の traceparent の形のタグは `traceparent` と名付ける。場所で名付けたタグが最初のタグの繰り返しなら注に言う。
  - **直した漏れ（提案 D）**: ページの `{{ T around 時刻たち within … }}` の時刻ごとの見出しが `times` に従わなかった（`RowsAbout` の `Apart`）。
  - **しなかったもの**（訳は DESIGN）: C（言い切りの語に check なしを言う: 言語に依る。節ごとに check を数える形も、中身のない check を誘うのでやめた）、E（行をまたぐ式、2 回目）、F（フェンスなしのページ、2 回目）。
  - **古い書き方だけの断り**: 足していない。さらい直して、§11.288 の線引きの外のものは無かった。
  - **手引き**: `write:logs` の 3.9 の表に `end next` の行、`tasks` の走りの段（「始まりを文言で見分けるな」を消し、「書き手が始まりを書くなら対と `end next`、書かないなら `runStart`」。`runStart` は表全体で決まる、の 1 文）。FEATURES、CHANGELOG（0.3.1 の節）、補完の説明（`end` の行）。
  - **読めなくなる本・答えが変わる本**: 無い。
  - **実物（`F:\tmp\Logs`）で見たこと**: 直す前の CLI で `end 終了 = false` の対が 14 行（`Studio version:` の行の数。`runStart(時刻 gap usual)` は 29）。**r58 が check なしで残した「`No license exist` は Studio を起動するたびに出る」は、14 回のうち 6 回だけ**（その文は誤りだった）。直した後の CLI（Release）で、r58 の本に `pair 起動`＋`end next` を足した写し: 起動 14 行、その check は 8 行で外れ、r58 が ✓ を付けた「サービスの起動はどれも Studio の起動の直後」も、起動の行で言い直すと 2 回のうち 1 回は外れる。`soro inspect` の下書きは `[{タグ4}]? [robot-request-id={robot_request_id}]? [{traceparent}]? {内容}`。書き出したページの `around` の見出しは `**2026-11-12 14:53:41**`（秒まで）。
  - **同じ回の感想（Lab の `trials/r58_20261217/impressions.md`）**: 「✓ は弱い主張にも付く」（上の実物の結果がその例。印は変えていない）と、**「人が自分で文法を書く道具としては敷居が高い。エンジニアは問いを投げて本とページを受け取る形が現実的」**。後ろは製品の向きの話: 利用者の判断待ち（何も変えていない）。
  - **確かめたこと**: 全テスト 2,009 件が Debug（名前の見張りつき）と Release で通った（`FiftyEighthTimeTests` 3 件）。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: パーサーの枝 1 つ、下書きの名前、ページの字。**次は 325 から**のまま。合成の本に `end next` の対は足していない: 終わらない対の道は前から合成の本にある）、e2e（拡張は補完の説明の 1 文だけ）、`Check-Xlsx`（書き出しの式は触っていない。`end next` の対のシートは見ていない）、VS Code の画面（`end next` の色: `next` は関数の色が付くはず。見ていない）、プレビューの `end next` の対のタブ（隠れた列の一覧は `GridEditor.Hidden` が外す: テストは CLI の報告で見た）、`ScalingProbeTests`（終わらない対と同じ道）。
  - **次の候補**: 新しい試用（r59）で、起動を書くログに `end next` が書かれるか、下書きのタグ名がそのまま使われるか。上の感想の 2 つ目（人が書くか、AI が書くか）を利用者と。合成の本（ランダム編集）に `end next` の対を 1 つ足す。手引きの長さ。

- **2026-12-17、その次のセッション: 59 回目の試用（Lab の `trials/r59_20261217`、DESIGN §11.291）。文法は変えていない**。始めに見たこと: 未 push は無い（`b136496` まで push 済み、その CI は走っている途中だった: 次に `gh run list` で見る）、作業ツリーは利用者のものだけ。利用者（11 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。提案 6 つと小さなこと 4 つを、実物のログ（`F:\tmp\Logs`、r59 の本とその写し）で 1 つずつ試してから決めた（表は DESIGN）。
  - **r59 のいちばん重い指摘（弱い check に ✓、SR282 が出ない。5 回目）の訳**: 弱い主張がピボットの列にあり、check は `all(稼働, 列)` だった。§11.289 の C で手引きが勧めた書き方で、SR282 は check に直に書かれた集計しか見ていなかった。**SR282 は、主張が名前で言う列の式もたどる**（`AnyRowDoes` の `Claimed`）。実物: `runStart` を外した r59 の本は、前は所見なしの ✓、今は SR282 と `✓?`。
  - **入れたもの**: (1) 上の SR282。(2) **SR283 を本全体に**: 同じ表の同じ条件の写しを、ページ・印・check・ピボットの列のどこにあっても言う。表にその条件の列があればその名前を（写し 1 つでも）、行の集まりの印・表がその行ならその名前を言う。1 つの表の中だけの写し・余白の隣り合う行の写しは言わない（`SayConditionsAgain`）。(3) **SR285（情報）**: 行の集まりの印が元の表の行の半分より多くに ★ を付けるとき（r59: 33,690 行のうち 26,880 行）。(4) `count(行 1 つの印)` の文面（「unknown name」と言っていた → SR212 で何であるかを言う）。(5) `soro_proposeBook` の `show: "findings"` が、行の変わらないページに「lines were taken out」と言っていた。(6) **見本 `samples/support/reading.soro` が `end.level` のままだった**（§11.289 の直し忘れ。Lab のレビュー `reviews/20261217-b136496/` の指摘）: `ended.level` に。全部の見本に「本に無い名前を言わない」を見るテストを足した。
  - **しなかったもの**（訳は DESIGN）: `runs 名前 of 表 …`（走りを行に持つ形はピボット・`end next` の対・`mark 名前 = 表 where … runStart(…)` と 3 つある。誤りは名詞が無いことでなく、主張を行について書くこと）、`rows 名前 = 表 where …`（条件の名前の 4 つ目。名前は列）、対の `col` の表の名前のない集計を by の行にすること（`by jobId` が今そう言う）、ラベルの `{{ }}`（2 回目）、問いの答えの長さを `spans` で、`{{ guess }}`。
  - **手引き**（`tasks`）: 起動に名前を付ける形（`mark Studio起動 = 全体 where … and runStart(…)`）、印と列の言い分け（見てほしい少数の行は印、多くの行の性質は列）、対の行のものを鍵で（`by jobId`）、問いの表に「直前のジョブ、終わっていたか」、`value 停止 = 全体[…]` と書いていた古い 1 行を `mark` に、「said in the page by its label」を name に。`write:logs` の 3.6 の表に 1 句。
  - **変わること**: 読めなくなる本・答えが変わる本は無い。所見（情報）が増え、列に出した弱い主張の check の印が ✓ → `✓?`。r59 の本（記録）には SR283 が 7 件・SR285 が 1 件。見本には出ない。
  - **触るときの注意**（DESIGN §11.291 にも）: 本に式を書ける場所を足したら `SayConditionsAgain` の `Look` にも。SR283 の条件は字で比べる。`dotnet test` は CLI を作らない: 実物を CLI で見る前に `dotnet build Soro.slnx`（今回 SR285 が「出ない」と 1 度見間違えた）。
  - **確かめたこと**: 全テスト 2,040 件が Release と Debug で通った（最後の形で。`FiftyNinthTimeTests` は 5 件と、見本ごとの 26 件: 直す前の `reading.soro` は SR201 で落ちることを CLI で見た）。ランダム編集の深い回 325〜330（Release、81 件 × 6 回 × 24 手 = 486 回、21 分）は全部一致。**次は 331 から**（増分の作りには触っていないが、本全体を読む所見を 2 つ足したので回した）。`soro check "samples/**/*.soro"` に新しい所見は無い（終わりの悪い 5 冊は前からのもの）。
  - **見ていないもの**: e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）、MCP 経由（CLI で通した）、VS Code の画面（所見の波線の位置）。
  - **同じ回に、Soro-Lab のセッション経由で届いた利用者の言葉（DESIGN §11.291 の終わり）**: (1)「古い文法を新しい文法に移行を促すエラーはすべて除去」、ただし (2)「ほかの言語に似ているが間違っている文法については、移行を促すエラーがあっても良い」。製品のコードをさらい直し、古い形を見分ける枝は残っていないことを確かめた（残る断りは今の文法の決まりで、文面は今の書き方だけを言う）。消したのは、古い形の断られ方を確かめるテストの行 3 か所と手引きの `refused now`。(3) **これからの物差し**:「多く使われている言語に慣れた AI やユーザーを混乱させる文法があれば、その言語に寄せる工夫も有効。ただし Soro の文法全体として一貫した形に」。**文法を置き換えたら、見本（`samples/`）も字で探す**（`end.level` が残っていた。今は見本のテストが名前の誤りを捕まえる）。
  - **コミットは `087c9b3`**（push していない）。`b136496` の CI は緑。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと所見（列ごしの SR282、本全体の SR283、SR285）が見える。Lab の `trials/README.md` に r59 の行を足した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **次の候補**: 新しい試用（r60）で、列に出した主張に SR282 が出て直されるか、SR283・SR285 が読まれるか（出すぎないか）、`by jobId` と `mark 名前 = … runStart(…)` が手引きどおりに書かれるか。手引きの長さ。

- **2026-12-18: 2026-12-17 のコードレビュー（Lab の `reviews/20261217-b136496/`、DESIGN §11.292）。高 2・中 8 と低の大半を直した。文法は変えていない**。始めに見たこと: CI は緑（`b136496`）、未 push は `087c9b3`・`b41dfc0` の 2 つ、作業ツリーは利用者のものだけ。
  - **A（高）対の行の「次」は `by` ごと**: `end next` の行は同じ `by` の次が始まるまで（その `by` がもう始まらなければ終わりなし）。終わらなかった対の行と `… to next` は、同じ `by` の次、その `by` がもう始まらなければ対の次（`by jobId` の対は今までどおり）。`Starts(pair)` が `by` ごとの始まりを持ち、`Remember`／`Recall` に替えた。
  - **B（高）**: 尋ねる行の側の bound が空でも、残りの bound を読み切る（失敗があれば行ごとの道へ）。`KeptByOrder`・`KeptByAsker`。
  - **C**: 時刻のセルが**失敗**した行は、時の節（`after`・`before`・`around`・`during`・`at`）で誤り。空は今までどおり時刻なし。ピボットの行も元の行の時刻の失敗を言う。速い道は `SomeFailed`＋`FailedOf` の `timed`。
  - **D**: 本に書いていない `終了.列` の行は、対ごとに 1 度の `EndRows`（`GroupOf` の鍵、条件の失敗は「分からない」）。
  - **E**: 無いログに寄る主張。無い表の下の check と、無い元に絞った結合表は `–`（SR284）。一部だけ無い・列ごしに無い表を数えるものは `✓?`（SR282）。`fit` の名前も表に数える。報告の claims の行も `✓?`・`–` を数える。
  - **F**: `runStart`・`runEnd` の端の行は、自分の時刻が空・失敗なら「始まり・終わり」と言わない。
  - **G**: MCP の roots の守りは、リンクをたどったディスクの上の場所で（`BookTools.WhereItIs`）。
  - **H**: 言語サーバーの `Long` は、`Busy` に入れてから始め、前の書き出しの後ろにつなぐ。
  - **I**: `CallRecord` は、例外の道でも記録できなければ渡さない。
  - **J**: 読めない本（SR1…・SR2… の誤り）は、MCP・CLI・エディタのどの出口からも書き出さない（`Exported.NotRead`。`soro export` は 1 で終わる）。
  - **L（低）で直したもの**: 図の目印 `SOROCHART…`、空いた道の判定、CLI のオプション（`--rows=5`、2 度、値の位置）と `soro check` の例外、窓の `sort`・`this.`・`last` を誰も読まない所でも言う、楽譜の SVG（SMIL、`@font-face` を残さない、`:is`）、ページの知らせの中身、`applyEdit` の 5 か所、絵の大きさの上限、FEATURES・手引きの印の説明。
  - **直していないもの**（訳は DESIGN §11.292 の終わり）: roots の fail-open ほか利用者の判断のもの、言語サーバーのプレビューの版と同期のハンドラ、空いた道の予約、診断コードの粒度、`gap usual` の中央値と逆順の時刻。
  - **答えが変わる本**: `by` が書き手で、終わらなかった行・`to next`・`end next` を使う本（区間が長くなる）。時刻の列に読めないセルがあり、時の節でその行に届く式（誤りになる）。無いログに寄る主張の印（✓ → `–`・`✓?`）。先頭・末尾の行の時刻が無い `runStart`・`runEnd`。読めなくなる本は無い。**`soro export` は、読めない本で 1 を返すようになった**（CI で使っていれば止まる）。
  - **確かめたこと**: `ReviewOf1217Tests` 10 件（A・B は直す前のコードで落ちることを見た）、`ToolTests` のリンク、`CallRecordTests`、`pageMessages` の単体 1 件（`npm run unit` 15 件）。全テスト 2,051 件が Release と Debug で通った。ランダム編集の深い回 331〜336（Release、81 件 × 6 回 × 24 手 = 486 回、19 分）は全部一致: **次は 337 から**（合成の本に `end next` の対 `opens` と、それを `at` で引く列を足した）。e2e（`-Build`）は全部通った。`npx tsc --noEmit` も通った。実物: `soro check "samples/**/*.soro"` の終わりの悪い 5 冊は前と同じ、r59 の本（`F:\tmp\Logs`）は前と同じ所見（SR283 7 件・SR285 1 件、check 4 つ）。`Check-Xlsx` は `samples/support/case-0412`・`samples/schedule` と走りの試しの本（走りは前から値で書く）。`soro export` が読めない本で 1 を返すことは CLI で見た。
  - **見ていないもの**: H を直に確かめるテスト（競合を起こす口が無い）、楽譜の SVG の変更を実物の Lily# の楽譜で（画面）、エディタの Export が読めない本で出す誤りの文（画面）、macOS・Linux でのリンクのテスト（CI で見る: 手元は Windows の junction）、`ScalingProbeTests`（静かな窓で。`end next` と `by`、`EndRows` はどれも行に比例する作り）、MCP 経由（単体テストと CLI で通した）。
  - **触るときの注意**は DESIGN §11.292 の終わりの 5 つ。
  - **コミットは `f4187de`**（push していない。未 push は `087c9b3` からの 4 つ）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引き（対の「次」、主張の印）と、リンク越しの書き込みの断り、読めない本の書き出しの断りが見える。Lab の `reviews/20261217-b136496/status.md` と `reviews/README.md` を書き換えた（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **次の候補**: Lab の `status.md` の残り（L の直していないもの）は利用者の判断か、困った例待ち。新しい試用（r60）は §11.291 の「次の候補」のまま。push の後の CI で、リンクのテスト（Linux・macOS はシンボリックリンク）と .NET 11 を見る。

- **2026-12-18、その次のセッション: 文法と手引きの監査（DESIGN §11.293）**。利用者:「一貫性のある使いやすいものになったか監査して。ガイドのドキュメントが冗長でないか、技術的に正しいかも見て。uipath のログに固有の内容は書かないようにして」。始めに見たこと: CI は緑（`b136496`）、未 push は 4 つ（`087c9b3`〜`df35bb9`）、作業ツリーは利用者のものだけ。
  - **やり方**: `GUIDE_FOR_LLM.md` の主張を 3 つに分けて、開発版の MCP（`soro-dev`）で 1 つずつ走らせた（サブエージェント 3 本、約 300 回）。食い違いを「手引きの誤り」と「道具の誤り」に分けた。
  - **道具の誤りを直した**（表は DESIGN）: ピボットの `count(where 額 > avg(t.額))` が組でなく表全体を数えていた（`QualifiedTable` が内側の集計へ降りていた）、solve が今の値の近くだけ直線の式（`if`）に `optimal` と言った（答えの点で確かめる）、`subject to x < 5` を黙って `<=` と読んだ（断る）、ゾーンを書く表と書かない表の突き合わせに何も言わなかった（SR228 の情報）、図・view の上の文章を読み返しに出さず所見にも数えなかった、問いの `around 印`・`X in シナリオ` を読まなかった、`order by`・`limit` が条件や `sort` の後ろで案内されなかった。
  - **手引き**: 誤り約 20 か所を直し（`!= empty`、対の行をキーで名指す例、`rows` が間の月を埋める、SR261 の 1 ファイル、列と同じ名前の表、ほか: DESIGN に一覧）、`tasks` の文法の言い直しを `write`・`write:logs` を指す形に削った（`TASKS_FOR_LLM.md` 77,005 → 約 65,900 字。`tasks:logs` 約 24,500 字）。`write` は約 61,400 字（上限 64,000）。
  - **UiPath 固有の名前を外した**（利用者の指示。これからも書かない）: 手引き 2 本・FEATURES・補完の説明・MCP の道具の説明・誤りの文の例を、架空の製品の名前（`Acme`・`agent`・`designer`・`auth`・`tray`、`Agent.log`、`*_Jobs.log`、`startedBy`・`elapsedSeconds`）に。コードの注釈、テスト、`samples/logs` のデータの名前（`2026-11-07_Execution.log`）と本の題はそのまま。
  - **文法の監査の結論**: 大きく割れている所は無い。見て変えなかったもの（`last(版 sort 時刻)` と `largest`、`after … within` と `around … after`、`in`・`at` の重なり、`runs` の中の順）と訳は DESIGN §11.293。直していない小さなこと（`150cm in m + 1m` の誤りの文、節の `lineCount()`、コンマの問いの「unexpected ','」、1 ファイルの中で時刻が戻る行）も同じ節。
  - **答えが変わる本・読めなくなる本**: 組の集計の条件の中で別の集計が表を名指す本、`subject to` の `<`・`>`（読めなくなる）、`if` で折れる式の solve（`not linear`）、ゾーンあり・なしのログを別の表で読む本に SR228（情報）。見本（`samples/`）に当たるものは無い（全テストの見本のテストが通った）。
  - **確かめたこと**: 全テスト 2,055 件が Debug と Release で通った（`SmallThingsOfMeasuringTests` に 5 件足した）。ランダム編集の深い回 337〜342（Release、81 件 × 6 回 × 24 手、20 分）は全部一致: **次は 343 から**。実物: `soro-dev` で、シナリオの `in`、組の集計、`order by` の案内、`tasks:logs`・`tasks:logs2` の読み出し。
  - **見ていないもの**: e2e（補完の説明の文字を変えただけ: `Server.Completion.cs`）、`Check-Xlsx`（集計の対象の決め方を変えた: ピボットの条件の中の `avg(表.列)` を Excel へどう書くかは見ていない）、VS Code の画面、`ScalingProbeTests`。手引きの `tasks` の中の例は、置き換えた名前では走らせ直していない（名前を変えただけ）。
  - **コミットは `a6fadcd`**（push していない。未 push は `087c9b3` からの 6 つ）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp reconnect soro` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r60）を、削った `tasks` で回す（Soro-Lab のセッション。文法の言い直しを消したので、`write:logs` を読まずに `tasks:logs` だけで書く回が困らないかを見る: 困るなら、指す先を読ませる 1 文を `tasks:logs` の頭に足す）。Lab の `kits/` の文に UiPath の名前や古い例があれば Lab のセッションが直す。DESIGN §11.293 の「直していないもの」。



- **2026-12-18、その次のセッション: 60 回目の試用（Lab の `trials/r60_20261218`、DESIGN §11.294）。足した語・消した語は無い**。始めに見たこと: CI の最後の走りは緑（`b136496`）、未 push は `087c9b3` からの 7 つ、作業ツリーは利用者のものだけ、Lab の `feedback/open/` は F0018 だけ。利用者（12 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r60 は §11.293（`tasks` から文法の言い直しを削った）の最初の回で、断り 0。提案 5 つとつまずき 7 つを、実物のログ（`F:\tmp\Logs`、r60 の本の写し）で 1 つずつ試してから決めた（表は DESIGN）。
  - **r60 の提案の多くは、今の文法でもう書けた**: `内容 not has "…"`（提案は `lacks`）、`{{ 過多 show 時刻, 版, at }}`（印に `show`）、`終了.at`（対の端の行）。r60 は `tasks:logs`・`tasks:logs2` だけを読み、`write:logs` を読んでいなかった（§11.293 の宿題「`write:logs` を読まずに困らないか」の答え: 困った）。**`tasks` のログの節の頭に「本を書く前に `write:logs` を 1 度読む」を足した**。
  - **入れたもの**: (1) 比較の後ろの比較（`A has "x" = false`、`A = B = true`、`1 < A < 5`）の断りが、書かれた字で書き方を言う（`ExprParser.Chained`。前は「unexpected '='」）。(2) コンマで並べた問いの読めない 1 つを、その訳で言う（§11.293 が突き止めていなかった「unexpected ','」: `Workbook.Unreadable` が全体の誤りを返していた）。(3) **ほかの表の行から作った表・行の集まりの印は、`show`・`hide` を自分で言わなければ、元の表が見せる列を見せる**（対から作った表だけがそうだった。印は `hide` した列を全部見せていた）。(4) SR283 が、ページの行の引用（`{{ 表 show … where 条件 }}`）も数える。(5) 日・時刻・月・数が並ぶグラフを数字で読むとき、省いた区間はその場所の 1 行（`2026-11-10 … 2026-11-24 (15) | 0 | 0`。`Chart.Run`、`Workbook.ChartLines`）。(6) `around` の時刻ごとの行: 少ない時刻の余りを多い時刻へ回す。(7) 問いの `… by … where runStart(…)` が `having` と誤って断られていた（`CallExpr.OfARun`、`OfGroups` の `AddsUp`）。
  - **しなかったもの**（訳は DESIGN）: `lacks`（`not has` の 2 つ目）、`flag 名前 = 条件`（`col` ＋ `hide` の 2 つ目で、条件の名前の 4 つ目）、対・ピボットの `col` が読む表の列と同じ名前のときの警告（列を持ってくるふつうの書き方に出る）、**overview が起動の行を見つけて `pair 起動 … end next` を出すこと**（実物で測ると、走りの頭に書かれる種類の 1〜3 位は起動の行でなく、本当の起動の行は 4 位: 誤った塊を貼らせる。代わりに、人が見分ける問いを手引きの問いの表に 1 行）。
  - **読めなくなる本・答えが変わる本**: 無い。見せ方が変わる（`show`・`hide` を持つ表から作った表と印、日付の並ぶグラフのページの表、`around` の行数）。所見 SR283（情報）が、ページの行の引用の写しにも出る。
  - **触るときの注意**は DESIGN §11.294 の終わりの 5 つ（比較の語を足したら `word`・`negated`、`Unreadable` と `Asked` は同じ断り、作った表の `Visible` の受け継ぎ、グラフを数字にするなら `ChartLines`、読み替えで作る集計は `OfARun`）。
  - **確かめたこと**: 全テスト 2,060 件が Debug（名前の見張りつき）と Release で通った（`SixtiethTimeTests` 5 件、`ThirtyFourthTimeTests` の 2 件の期待値を新しい表の形に）。実物のログで MCP の `soro-dev`（Debug）: 断りの文面 3 つ、`hide` と印、SR283 の 2 件、ページのグラフの表、`around` の 3 つの時刻（1・15・14 行）、走りの頭の種類の問い。ランダム編集の深い回 343〜348（Release、81 件 × 6 回 × 24 手、21 分）は全部一致: **次は 349 から**。`npm run build`・`npm run unit`（15 件）、e2e（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`）は全部通った。
  - **コミットは `f19ceff`**（push していない。未 push は `087c9b3` からの 8 つと、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと断りの文面が見える。
  - **見ていないもの**: `Check-Xlsx`（書き出しの式には触っていない。作った表の見せる列が変わるので、Excel のシートの隠れた列は変わりうる: 見ていない）、VS Code の画面（作った表・印のタブの列）、静かな窓での速さ（`Compare` の終わりの比較 1 つ、グラフを読むときの小さな輪）。Lab の `trials/README.md` に r60 の行を足した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。
  - **次の候補**: 新しい試用（r61）で、`write:logs` が読まれるか（`not has`・`終了.at`・`{{ 印 show … }}`・`hide` が手引きどおりに書かれるか）、「起動」に `pair … end next` が書かれて check が付くか（r54 から 7 回続いた宿題: 今回は問いを 1 行足しただけ）、SR283 がページの「数＋一覧」に出すぎないか。手引きの長さ。

- **2026-12-18、その次のセッション: 修正ブリーフとテストの差（Soro-Lab のセッションからの依頼）と、61 回目の試用（Lab の `trials/r61_20261218`）。DESIGN §11.295。足した語・消した語は無い**。始めに見たこと: CI の最後の走りは緑（`b136496`）、未 push は `087c9b3` からの 8 つ、作業ツリーは利用者のものだけ、Lab の `feedback/open/` は F0018 だけ。
  - **ブリーフ（Lab の `reviews/20261217-b136496/soro-review-fix-brief-20261218.md`）の差は、テストだけ**（製品のコードは変えていない）: (1) 見本のテストが Error の所見の全部を見る（除くのは SR401 だけ。前は名前の誤り 6 種）。見るのは git が追う見本（`Equivalence.Shipped`）: 利用者の未追跡の 3 冊（`samples/budget/actual*.soro`）は古い書き方で SR110 が出るが、利用者のものなので見ない。「直す前の `reading.soro` で落ちる」はテストの中で作る。(2) 空の bound だけなら 0 行で誤りでないこと、なめる行の側が失敗するとき `count`・`first`・`last` が行ごとに尋ねる形と文面まで同じこと（9 通り × 7 行。直す所は無かった）。(3) `end next` の同じ時刻の始まり（§11.292 の決まりをテストに）。
  - **r61 で入れたもの**: (1) **SR283 が、作った表（対、`where` で残した表、行の集まりの印）の行に書いた条件に、元の表の条件の列の名前を言う**（`沈黙 where 発信 = "…"` → `沈黙 where サービス`。r61 の提案 D）。(2) `around` の「rows alike」の注に、その行の中身を 40 字まで。(3) 手引き 2 か所: `after ROW to next` の「次」は、1 度しか始まらない `by`（ジョブの id）では対の次の行（§11.292 の A を手引きが言い落としていた）。
  - **しなかったもの**（訳は DESIGN）: `runs()`・`runStart(by …)` の引数の省略（3 回目）、`flag`（2 回目）、フェンスなしのページ（3 回目）、下書きが同じ値のタグを `{_}` に、等式の両辺が同じ条件の check への所見、「たび」に check なし。**次にこれらが来たら、§11.295 と、そこが指す §11.289 の B・§11.294・§11.281 を先に読む**（同じ訳で 2〜3 回見送っている）。
  - **気づき**: r61 は、`tasks` のログの節の頭の「本を書く前に `write:logs` を 1 度読む」（§11.294）があっても `write:logs` を読まなかった。それでも断り 0 で、`write:logs` の書き方（`終了 is empty`、端の行、`to next`）は書けた。「起動するたび」の check なしの主張は r54 から 8 回目（今回も本人が後で気づいた）。
  - **読めなくなる本・答えが変わる本**: 無い。所見 SR283（情報）が増える（r61 の本に 1 件）。
  - **確かめたこと**: 全テスト 2,061 件が Debug（名前の見張りつき）と Release で通った（`SixtyFirstTimeTests` 2 件、`ReviewOf1217Tests` に 2 件、`FiftyNinthTimeTests` に 1 件。見本のテストは git が追う本だけになり、その分減った）。実物のログ（CLI、Debug）: r61 の本に SR283 が 1 件、`沈黙 where サービス` に直した写しは所見なしで印は同じ行、`around` の注に中身。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: 所見が条件の列を引く所と、問いの答えの注だけ。**次は 349 から**のまま）、e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）、MCP 経由（CLI で通した）、`Equivalence.Shipped` の CI での動き（Linux・macOS の git。聞けなければ全部の見本を見る作りで、CI の checkout に未追跡の本は無い）。
  - **その後（同じセッション、利用者の依頼）**: `samples/budget/actual.soro`・`actual-pivot.soro`・`actual-pivot3.soro` を今の書き方に直して（`cols 月` → `across 月`、`actual-pivot3` は `total 計`）コミットした。3 冊とも git が追う見本になり、見本のテストが見る。未追跡で残る利用者のものは `samples/fixed/stock-2.soro`、`samples/scenarios/ほえほえデータ.csv` と `samples/scenarios/work.soro` の変更。
  - **次の候補**: 新しい試用（r62）で、SR283 が対の行の条件に出て直されるか（出すぎないか）、「起動」に `pair … end next` と check が付くか。手引きの長さ。

- **2026-12-18、その次のセッション: 62 回目の試用（Lab の `trials/r62_20261218`、Steam のログ 39 万行）。DESIGN §11.296**。利用者（13 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。提案 10 と道具の指摘 6 を、同じ Steam のログで試してから決めた（表は DESIGN）。
  - **入れたもの**: (1) **`during A to B`**（A が始まった時から B が終わった時まで、両端を含む。行・時刻・日付・問いの場所。`after A before B` は間で、その秒の行が外れる: 実物で 49,291 と 49,301。2 度見送っていた範囲の書き方を、別のものと分かって入れた）。(2) **pair が元の表の時刻を本の行から知る**（複数の元の表なら元の時刻の列。`time` が要らない。無いときの SR110 は連鎖の SR201 を出さない）。(3) **`except 表`**（その表が読むファイルを外す。下書きもそう書く: ファイル名の列挙は、翌日のファイルを 2 つの表が読む）。(4) **pair の `col` が始まりの行の列と同じ名前なら pair の列**（`開始.列` は元の始まりの行を読むように）。(5) `level()` が `VERBOSE1`・`DEBUG3` を読む。(6) `text(n, "X8")`（整数の 16 進、負は 32 ビット）。(7) **一部のファイルで確かめた本の所見の頭に、そうと言う 1 行**。全部を読んだ本が手元にあり、ファイルの読み方が同じなら、`soro_proposeBook` は全部で計算する（`BookWriter.ReadsAsBefore`）。(8) `edits` が断られたときも、その本を 10 分覚え `draft: true` で直せる。(9) **下書きの `zone` を、ファイルの最後の行の時刻と最終更新時刻で決める**（実物: 前は `+00:00` で誤り。今は `+09:00` と根拠の注）。手引き: 3.1（`except 表`、1 種類のファイルだけの列は表に分けて `of`）、3.2（VERBOSE1）、3.5（書き出したページは成り立つ主張に印を書かない: T3 は不具合でなかった）、3.8（`"X8"`）、3.9（`time`、pair の自分の列）、3.11（`during A to B`、区間の名前は行の集まりの印）、`tasks` の 2 か所（括弧の中の裸の名前、`during 再起動 to 起動失敗`）。
  - **しなかったもの**（訳は DESIGN）: `of` に stem を取らせる（G1: 表に分けて書ける）、`level` の対応表、`ntstatus()`、`flag`（4 回目）、回ったファイルの始まりの所見（T5）、`around` の要約（T6）。
  - **答えが変わる本**: `level()` の `VERBOSE1` ほか（文字のままから Trace ほかに）、`開始.列` が元の始まりの行（同じ名前の自分の列が無ければ同じ値）。読めなくなる本は無い。
  - **触るときの注意**は DESIGN §11.296 の終わりの 4 つ。
  - **確かめたこと**: 全テスト 2,073 件が Release で通った（Debug は `LspTests.A_cell_typed_in_a_filtered_preview…` が全体の中で 1 度落ち、単独では通った）。`SixtySecondTimeTests` 9 件。実物の Steam のログで CLI と MCP の `soro-dev`。ランダム編集 349〜354（486 回）は全部一致: **次は 355 から**。
  - **見ていないもの**: e2e（拡張には触っていない。VS Code の色付け・補完に `except` の表の名前は無い）、`Check-Xlsx`（書き出しの式は触っていない: `during A to B` は前から値）、静かな窓での速さ（`ReadsAsBefore` は本を 1 度読み直す、`LeftAfter` はほかの表の一覧を引く）。Lab の `trials/README.md` に r62 の行を足した（Lab の commit はしていない）。
  - **コミットは `30cf72a`**（push していない。未 push は `087c9b3` からの 11 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと答えが見える。
  - **次の候補**: 新しい試用（r63）で、`during A to B` が `after … before … + 1s` の代わりに書かれるか、下書きの `except 表` と `zone` の注が読まれるか、一部のファイルの所見の頭の 1 行で読み流しが減るか。T5（回ったファイルの始まり）が再び来たら DESIGN §11.296 の「しなかったもの」から。

- **2026-12-18、その次のセッション: 63 回目の試用（Lab の `trials/r63_20261218`、Steam のログ 39 万行）。DESIGN §11.297**。始めに見たこと: CI の最後の走りは緑（`b136496` の後の走りも成功）、未 push は `087c9b3` からの 12、作業ツリーは利用者のものだけ。利用者（14 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。r63 は断り 0、下書きは一字も直さずに通った。提案 7 と道具の指摘 3 を、同じ Steam のログで試してから決めた（表は DESIGN）。
  - **入れたもの**: (1) **`series()` が回したファイルの語（`.previous`・`.old`・`.bak` ほか）と `app.log.1` を落とす**（定義の「1 つの書き手」どおりでなかった。下書きも `of logs = series()`）。(2) **SR286**: 回すフォルダで `TABLE["FILE:LINE"]` と書いた名前つきの印に、中身と時刻で行を指す 1 行（`first(全体 where 内容 has "…" at 時刻)`）を言う。(3) **`日付.weekday`**（`"Mon"`〜`"Sun"`、週の順、曜日でない文字との比べは SR303、Excel は `CHOOSE(WEEKDAY(…,2),…)`、補完）。(4) **SR283 が本の時を持つ時の節（`during 切断 to 再接続`）つきの条件の写しも言う**（不具合: 時の節の前で切って列の名前だけになっていた）。(5) overview の「How grave」がレベルのある行だけを数え、書かない書き手を 1 行で。(6) `has any (…)` の問いが語ごとの数を言う。手引き: `.weekday`、`series()`、回るログの場所（3.6）、数 / 長さ = `1/s`、パターンの中の `\`。
  - **しなかったもの**（訳は DESIGN）: 「毎秒何回」の語（今の文法で `count(…) / (終 - 始)` → `142 1/s`）、場所に時刻を足す新しい書き方、「すべて」の文への所見（3 回目、言語に依る）。
  - **答えが変わる本**: `series()` の値（`console_log.previous` が `console_log` に）。所見 SR286・SR283 が増える。読めなくなる本は無い。
  - **確かめたこと**: `SixtyThirdTimeTests` 15 件、全テストを Release（2,088 件。最初の回で落ちた 2 件は期待値と補完の漏れ: 直した）と Debug で。実物の Steam のログで MCP の `soro-dev`。
  - **`Check-Xlsx`（実物の Excel）**: `.weekday` の試しの本で、`>= "Sat"` が Excel では文字の比べになり 30 個中 5 個が食い違うのを見つけ、`MATCH(…,{"Mon",…},0)` で比べるように直した（30 個とも一致）。見本全体では回していない（`.weekday` を使う見本は無い）。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない。**次は 355 から**のまま）、e2e（補完の項目を 1 つ足しただけ）、VS Code の画面。
  - **コミットは `1401198`**（push していない。未 push は `087c9b3` からの 13 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引きと所見（SR286、時の節つきの SR283）、`.weekday`、`series()` が見える。Lab の `trials/README.md` に r63 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r64）で、SR286 の 1 行がそのまま貼られるか、`.weekday` と `count / 長さ` が手引きどおりに書かれるか、回したファイルを `元 = "…"` 1 つで書くか。「すべて」の文の check 漏れは言語によらない手がかりが見つかるまで見送り。

- **2026-12-18、その次のセッション: 64 回目の試用（Lab の `trials/r64_20261218`、Steam のログ 39 万行）。DESIGN §11.298**。始めに見たこと: CI の最後の走りは緑、未 push は `087c9b3` からの 14、作業ツリーは利用者のものだけ。利用者（15 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r64 は断り 0、下書きは一字も直さずに通った。r64 は `write` の本体を読まず、`.weekday`（§11.297）を知らずに `text(日, "ddd")` と書いた。
  - **入れたもの**: (1) **`around` はどの `where` の終わりにも**（表・ピボット・行の集まりの印・`where around …`。表の下の `around` の行は消した。時刻に印の名前と式の行も。`first(app)` の閉じ括弧を削っていた前からの不具合を直した。問いの「本に書くなら」はピボット 1 つ）。(2) **`A / B in %`**（割合を百分率で。`text(…, "0%")` の代わり）。(3) **SR287**（同じ表の行を式のキーで何度も書いた: `mark NAME = 表[…]` を言う）。(4) **SR227 は、`secret(` を書いた本では情報**。手引き: 3.4 の `around`、3.6 のピボットの行の印、3.9 の「書き手 1 つの pair は行の集まりの印から」「終わりと同じ秒の行は `at this.終了`」、4 章の `in %`、`tasks` の `by 時刻.weekday` と `in %`。
  - **しなかったもの**（訳は DESIGN）: `flag`（5 回目）、`of` に書き手の値、`share(…)`、時刻が空の集計を空に（C2: `this.発信` が空の条件と同じく 0・false）、SR268 の言い方、終わらなかった対の 2 通り、AppID の名前。
  - **読めなくなる本**: 表の下の `around` の行（SR110。`where … around …` に）。見本に当たるものは無い。**答えが変わる**: 問いの答えの「本に書くなら」、SR227 の重さ。所見 SR287 が増える。
  - **触るときの注意**は DESIGN §11.298 の終わりの 3 つ（`TableDecl.Where` は `around` を含まない、`where` は `BookParser.Narrow` を通す、`About` の時刻の種類と `ReadWhileMade`）。
  - **確かめたこと**: `SixtyFourthTimeTests` 5 件、全テスト 2,093 件が Debug（名前の見張りつき）で通った。Release は 1 件（`ThirtySeventhTimeTests` の SR227 の期待値: 意図した変化）を直して、そのテストを Release で回した。実物の Steam のログで MCP の `soro-dev`（数は DESIGN）。ランダム編集の深い回 355〜360（Release、81 件 × 6 回 × 24 手、23 分）は全部一致: **次は 361 から**。
  - **コミットは `5c0f022`**（push していない。未 push は `087c9b3` からの 15 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引き・`where … around`・`in %`・SR287 が見える。Lab の `trials/README.md` に r64 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r65）で、`where … around` が印・ピボットに書かれるか、割合が `in %` で書かれるか、`at this.終了` と行の集まりの印からの pair が手引きどおりに書かれるか。`flag` が 6 回目に来たら、§11.294・§11.298 の訳を先に読む。
  - **見ていないもの**: e2e（補完の語と色付けの行の語から `around` を外しただけ）、`Check-Xlsx`（`in %` は Excel へ同じ数を書く: 百分率の書式は付けない）、VS Code の画面。

- **2026-12-18、その次のセッション: 65 回目の試用（Lab の `trials/r65_20261218`、Steam のログ 39 万行）。DESIGN §11.299**。始めに見たこと: 未 push は `087c9b3` からの 16、作業ツリーは利用者のものだけ（`samples/scenarios/work.soro` ほか: 触っていない）。利用者（16 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r65 は断り 0、下書きは一字も直さずに通った。r65 は `write` の本体を読まず、`text(n, "X8")` を知らなかった。
  - **入れたもの**: (1) **`starts`・`ends` は字のまま**（`終了コード starts "-1073"` が 0 → 6。数を「それだけの数」と見るのは `has` だけ。§11.280 で類推で広げていた）。(2) **曜日のピボットは週の順、`every day` で 7 日**（行の無い曜日は 0）。(3) **SR288**（`mark = first(…)` が回したログの残る最古のファイルの最初の行: 「残っている最初の行で、始まりではない」。r62 の T5 の 2 回目）。(4) 一部のファイルで確かめた答えの表の行数に `≈`、所見の頭の 1 行に SR227 の件数。手引き: `write` 4 の `starts`、`.weekday` の `every day`、3.6 の SR288、`tasks` の「いちばん混んだ 1 秒」（`by 秒 = floor(時刻, 1s) sort n desc top 1`）・「文の中で id の名前を 1 つ」・パスの名前（`rightOfLast(find(…))`）。
  - **しなかったもの**（訳は DESIGN）: 文字の別の書き方（`r"…"`・`/…/`）、パスの型、集計の入れ子・`rate()`・overview の混んだ 1 秒、系列ごとの `format`（§11.296 の G1）、`around` を元ごとに（2 回目）、日本語の曜日。
  - **答えが変わる本**: `starts`・`ends` の内側の端が数字の条件（長い数の頭にも当たる）、ピボットの曜日の行の順。所見 SR288 が増える。読めなくなる本は無い。
  - **確かめたこと**: `SixtyFifthTimeTests` 4 件、全テスト 2,097 件が Release と Debug（名前の見張りつき）で通った。実物の Steam のログで MCP の `soro-dev`（数は DESIGN）。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: ピボットの値の並べ方と埋め方だけ。**次は 361 から**のまま）、`Check-Xlsx`（`starts`・`ends` が端の数字でも LEFT・RIGHT の式に、曜日のピボットの行の順: 実物の Excel では見ていない）、e2e と VS Code の画面（図の曜日の順）。
  - **コミットは `7a9a6c0`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引き・`starts`・SR288 が見える。Lab の `trials/README.md` に r65 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r66）で、SR288 が読まれてページが「残っている最初」と書くか、「混んだ 1 秒」が問い 1 つで書かれるか。`Check-Xlsx` で `starts "-1073"` と曜日のピボット。

- **2026-12-18、その次のセッション: 66 回目の試用（Lab の `trials/r66_20261218`、Steam のログ 39 万行）。DESIGN §11.300。足した語は無い**。始めに見たこと: CI の最後の走りは緑、未 push は `087c9b3` からの 18、作業ツリーは利用者のものだけ。利用者（17 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r66 は断り 0、下書きは一字も直さずに通った。提案 8 と道具の指摘 4 を、同じ Steam のログで試してから決めた。
  - **入れたもの**: (1) **SR289**（情報）: `after ROW`・`before ROW`（ROW はログの行 1 つ）が、ROW と同じ時刻の条件の行を落とすとき、数と含め方（`around ROW before 0s after W`）を言う。余白の値・印・check、ページの `{{ }}`、式の問いの答え。r62・r64・r66 と 3 回、2 つの数が合わないことでつまずいていた。**実物で r66 のページの「その後 30 分の失敗 0 行 ✓」の弱さが分かった**（復帰と同じ秒に 11 行）。(2) **SR262 が対にする列を言う**（ひとりで来た終わりがどれも、前に始まった行と同じ値を持つ列: `by PID`）。(3) **同じ行の集計の集計（`max(count())`）は SR216 で断る**（評価器と名前の見張りが同じ `SameRowsWrong`）。手引き: `tasks` の pair の段（1 つが何行も始める: `by` その id、`終了.終了コード`）、時の節の罠（同じ秒、`around … before 0s after …`）、騒ぎの始まり（行の集まりの印＋`last(… where runStart(…) before X)`）、`write:logs` 3.11 の `after` の行。
  - **今の文法で書けたもの**: 提案 1・2（`pair … by PID` と `終了.終了コード`: 実物で 57 行、各プロセスの終了コード）、6（騒ぎの始まり 08:02:40、窓の当て推量なし）、4（間隔の中央値は `median(next(時刻) - 時刻)`）、7（`text(n, "X8")`）。
  - **しなかったもの**（訳は DESIGN）: `once within`、2 つの式の `by`、`of 系列名`（4 回目）、`interval()`、`from X within`、`ntstatus()`、SR227 の文言。
  - **答えが変わる本**: `max(count())` の形は SR216 に。所見 SR289 が増え、SR262 の文が `by` を言う。読めなくなる本は無い。
  - **触るときの注意**は DESIGN §11.300 の終わりの 2 つ。
  - **確かめたこと**: `SixtySixthTimeTests` 5 件、全テスト 2,102 件が Debug（名前の見張りつき）と Release で通った。実物の Steam のログで MCP の `soro-dev`。ランダム編集の深い回 361〜366（Release、81 件 × 6 回 × 24 手、22 分）は 78 件が一致、**3 件が落ちた: どれも前からのもの**（`git stash push Soro.Core` で今回の変更を外した版でも同じに落ちることを見た）。**次は 367 から**。
  - **見つけて直していない前からの食い違い 2 つ（次のセッションで最初に見る）**: (1) **`samples/pl/pl.soro` の 366 番**（outline と disk の 2 通り）: 手順 7・8・10・17（`科目表` に `where 区分 != "費用"`、entries.csv の行を消す、改行を CR だけに、もう 1 行消す）。開き直した本は `損益.営業利益` に SR208「'販管費' is a column of '取引'…」を言い、増分の本は言わない（across の列が `where` で消えた後の名前の解決の記録漏れと見立てた。確かめていない）。再現: `$env:SORO_FUZZ='1'; $env:SORO_FUZZ_STEPS='24'; $env:SORO_FUZZ_FROM='366'` で `--filter "FullyQualifiedName~RandomEditTests&DisplayName~pl.soro&DisplayName~outline"`。毎回落ちる。(2) **合成の本（many rows）の 363 番**: 手順 11 で NullReferenceException（`GetCell` ← `MeasuredUnits` ← `SayTypedTimes`）。手順 10 が `items` に `key spans_ended_alone`（pair が作る隠れた列の名前）を書いた後。**時間に依る**: `SORO_FUZZ_ONLY='0,1,…,11'` で 4 回に 3 回落ちる（手順 1・11 の「given up first」= 途中で見捨てた計算の後）。変更前の版でも 4 回に 3 回。
  - **見ていないもの**: e2e（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）、VS Code の画面、静かな窓での速さ（SR289 は時の節を持つ集計ごとに `at` の数え 1 回、SR262 の列探しはひとりの終わりがあるときだけ）。
  - **コミットは `31f2092`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引き・SR289・SR262 の `by`・`max(count())` の断りが見える。Lab の `trials/README.md` に r66 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 上の前からの食い違い 2 つ。新しい試用（r67）で、SR289 が読まれて `around … before 0s after …` が書かれるか、1 つが何行も始めるログに `by` の id が書かれるか。
- **2026-12-18、その次のセッション: 67 回目の試用（Lab の `trials/r67_20261218`、Steam のログ 39.5 万行）。DESIGN §11.301**。始めに見たこと: CI の最後の走りは緑、未 push は `5d57542` までの 2、作業ツリーは利用者のものだけ。利用者（18 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。提案 8（小さなこと 3 を含む）を、同じ Steam のログで試してから決めた。
  - **入れたもの**: (1) **`"` を含む文字は逆引用符 `` `…` `` で、ログのとおりに**（4 回目の要望。文字ごとに書き方は 1 つ: `""` を重ねる書き方は SR111 で断って逆引用符の形を言い、`"` の無い文字の逆引用符も断る）。式・行の言葉（`format`・`pattern`・`find`・`level`・`title`・`legend`・`exclude` ほか）・答え・下書き・所見の案が同じ決まり。文字の内外をたどる所は `Lexer.Step`・`Texts()`・`ReadText`、書くのは `Lexer.Literal`、行の言葉は `BookParser.TextOf` に寄せた。(2) **`across … every`**、数の `every N`（`.hour`・`.minute`・`.second`・`.month` の `every 1` は一巡すべて: 0〜23 時）。(3) ピボット・pair が元の表に作る列を元の表の「not shown」に並べない。(4) **overview が「誰も書かなかった」時を 1 度言い**、ほかが書いている間の沈黙を挙げる（同時に止まって戻った書き手は 1 行）。手引き: `write` 4 の文字、`tasks` の `"` の段。VS Code の色付けに逆引用符の文字。
  - **しなかったもの**（訳は DESIGN）: `find` が空の訳（1c）、`spans` の丸め、手で書いたコード・識別子の所見、テキストのログの pair の雛形（§11.294 のまま）、✓ の位置、長い条件の SR283、問いの同時。
  - **読めなくなる本**: `""` を重ねた文字、行の言葉の引用符の中に `"` を字のまま書いた本（`format "{a} "{b}""`）。どちらも断りの文が逆引用符の形を言う。見本に当たるものは無い。**答えが変わる**: `"` を含む値の見せ方、元の表の「not shown」、overview の沈黙の節。
  - **確かめたこと**: 全テスト 2,107 件が Release と Debug（名前の見張りつき）で通った（`SixtySeventhTimeTests` 5 件、前の決まりのテスト 4 件を新しい決まりに）。`npm run build`・`npm run unit`、e2e（`-Build`）全部通った: **e2e の補完の語の順の期待値が §11.298（表の下の `around` を消した）から古いままだった**（その回は e2e を回していない）のを直した。実物の Steam のログで MCP の `soro-dev`。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: 読み方とピボットの値の並べ方だけ。**次は 367 から**のまま）、`Check-Xlsx`（`every` のピボットは前から値で書く）、VS Code の画面（逆引用符の色）。
  - **前からの食い違い 2 つ（r66 の回で見つけた `pl.soro` の 366 番と合成の本の 363 番）は、まだ見ていない**: 上の r66 の項の再現の手順から。
  - **コミットは `89ac94c`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい手引き・逆引用符の文字・`across … every` が見える。**入れ直す前の版は `""` を読み、入れ直した後は断る**。Lab の `trials/README.md` に r67 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 前からの食い違い 2 つ。新しい試用（r68）で、`"` を含む文字が逆引用符で書かれるか（手引きの 1 行で足りるか）、`across … every 1` が書かれるか。

- **2026-12-18、その次のセッション: ランダム編集の前からの食い違い 3 つを直した（DESIGN §11.302）。試用なしの回**。始めに見たこと: CI の最後の走りは緑、未 push は `81fdab8` までの 4、作業ツリーは利用者のものだけ（`samples/scenarios/work.soro` ほか: 触っていない）、新しい試用（r68）は無い、Lab の `feedback/open/` は F0018 だけ。
  - **直したもの**: (1) `pl.soro` の 366 番: 作れなかったピボットの上で名前の確かめが「言えない」と黙ったことを記録しておらず、作れるようになった版が使い回した（`Named` が `Unsure` のとき `Note(t.Rows)`）。(2) 合成の本の 363 番: `key` に pair が作る隠れた列（`spans_ended_alone`）を書くと、その表から作った表の `Keys` に null が入り、ページのある本が NullReferenceException（**ふつうに開いた本でも毎回落ちた**。「時間に依る」は見え方だけ）。隠れた列はキーにならない（SR205）。(3) 合成の本の 372 番（(1)(2) の後の深い回で見つけた）: 時刻の列を探す間（`TimeOf`）に計算した 0 行目のセルが、自分の列で並べる表の SR215 を残した（`Unmade` も `t_foundMeanwhile` を進める）。どれも `git stash push Soro.Core` で前からのものと確かめた。
  - **読めなくなる本**: 隠れた列の名前を `key` に書いた本（SR205）。ほかは開き直した本と前の版から作った本が揃うだけ。
  - **縮め方の道具（次に使える）**: 食い違った瞬間の本とファイルを `Compare`（`RandomEditTests.cs`）に一時コードで書き出し、性質（例: 0 行目だけ SR215）を保つまま本の行を 1 つずつ削る使い捨てのテストを、直す前のコードで回す（372 番は 8 行に縮んだ）。一時コードは消した。
  - **確かめたこと**: 新しいテスト 3 件（`IncrementalBookTests` 1、`WorkbookTests` 2。どれも直す前に落ちる）、全テスト 2,110 件が Release と Debug で通った。深い回 373〜378（Release、486 回、23 分）は全部一致。**次は 379 から**。
  - **見ていないもの**: e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）、静かな窓での速さ（`Named` の `Note` は「言えない」ときだけ、`Unmade` は 1 行）。
  - **利用者の問い（GPU で速くできるか）への答え**: 勧めない。重いのは文字の仕事と行ごとの式、数は Excel と揃えるため `decimal`（GPU に無い）、速さの芯は増分の計算（1 文字のあと 19 ms）で往復の費用が勝つ、依存と 2 通りの道の借金。速くするなら先に、型の決まった列を値の配列で持つ（メモリが今の限界: §11.273）→ CPU の SIMD。決めてはいない（利用者の判断待ちではなく、提案として答えた）。
  - **コミットは `9b65fc3`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI が使う版に 3 つの直しが入る。
  - **続けて（同じセッション、利用者:「同じ系統の食い違いを追って」）: DESIGN §11.303**。深い回 379〜384 は全部一致（新しい食い違いは出なかった）。コードを読んで、(1) と同じ形（名前の確かめが「言えない」で黙り、何も記録しない）を `Names.cs` にあと 2 か所見つけて直した: `AggregateWrong` の `Unsure(source)`（`count(p where levle = 1)` で p が作れなかったピボット。テストで再現: 直す前に落ちる）と `PathWrong` の `!table.Built`。どちらも `Note(…Rows)`。これで `untold = true` にする所は全部、何を見たかを記録する（式の深さの 1 か所を除く）。(2) と同じ形（キーを名前で引き直す `!`）の残り 3 か所は、元の表の列を全部写すか、隠れた列がキーになれなくなったので null にならない（読んで確かめた）。(3) と同じ形（表を作る間だけの誤りをセルに残す）は、SR305 と SR215 のほかに見当たらなかった。全テスト 2,111 件が Release と Debug で通り、深い回 385〜390（486 回、23 分）は全部一致。**次は 391 から**。
  - **次の候補**: 新しい試用（r68）。列を値の配列で持つ設計（§11.273 の「セルの持ち方」）を進めるなら、静かな窓で測る計画から。

- **2026-12-18、その次のセッション: テクサポへの紹介の準備（DESIGN §11.304、`5a14cc6`）**。利用者:「競合製品も機能が充実してきた。早めに社内のテクサポエンジニアに紹介できる状態にしないといけない」。始めに見たこと: CI は緑、未 push は `2c0e646` までの 4、Lab の `feedback/open/` は F0018 だけ。
  - `docs/SUPPORT_LOGS.md` の通しを今の版で作り物の zip に当てて頭から回した: 文法はそのまま通った。穴は入口: **拡張に CLI が無かった**。拡張が `soro` を持ち、VS Code のターミナルの PATH に置く（`src/cliPath.ts`）、zip を右クリックで本に、文書に「0. 入れるもの」。全テスト 2,111 件（Release）、e2e は全部通った（2 手を足した）、VSIX に `soro.exe` が入ることを見た。
  - **紹介を止めている最大のもの: Marketplace は 0.3.0（12-16）のまま**。SUPPORT_LOGS とひな形（Lab の `kits/support-uipath`）は今の文法（`of`、`largest`、`this`、逆引用符ほか）で書かれ、0.3.0 では読めない。CHANGELOG の `## 0.3.1` の節の版の番号（文法が大きく変わったので 0.4.0 が妥当）とタグは利用者。
  - **見ていないもの**: 入れた拡張の実物の VS Code でのターミナル、macOS・Linux の `server/soro`（release の CI でだけ作られる）。文書の概観の抜粋は 12-17 の zip のもの（今の見出しと違う）。
  - **続けて（同じセッション、利用者が 0.4.0 を了承）: リリースの準備**。CHANGELOG のいちばん上の節を `## 0.4.0` にし、頭の段落を書き直した（テクサポの筋、21 回の試用、文法を 1 つの書き方に。本の書き方が変わったものと黙って答えが変わるもの）。`Check-Xlsx` を見本 25 冊（`git ls-files` の全部）で回し、全部一致・修復なし。Lab のひな形 `kits/support-uipath/case-template.soro` の SR283（同じ条件を 2 度）を `mark 未完 = ジョブ where 終了 is empty` に直し、`F:\tmp\Logs` で所見 0・ページを書き出せた（**Lab の commit はしていない**）。README の「Not there yet」は今も正しい。
  - **続けて: プレビューのピボットの rows が本に書かれなかった（§11.305、利用者の報告）**。`across` の無いピボットと `count()` のピボットで、サーバーが省いた null が undefined になり、知らせの形の確かめが黙って捨てていた（0.3.0 にもある）。grid.js で `?? null`、捨てた知らせは `console.warn`、試験台はサーバーと同じに null を省く。Chrome の試験台で確かめた、`npm run unit` 16 件、e2e 全部通った。**実物の VS Code の画面では見ていない**（VSIX の作り直しが要る）。
  - **続けて: 補完を文法と突き合わせた（§11.306、利用者:「補完入力が漏れなく実装されていることを確かめて」）**。行の頭の語は pair の `mask`・`stripes` だけ抜けていた。大きい抜けは式の途中の語（一つも出していなかった）: `ExprParser.WordsAt` が構文解析器に聞いて出す。集計の中は読んでいる表の列、行の後の点は列・`at`・`time`、行の言葉の後ろ（`mark`・`mask`・`zone`・`weekend`・pair の `end`・`gap`・`through`・`subject`・`every`・書式の型・`{{ 表 ` の問いの語）。`CompletionGrammarTests` は塊の語を解析器の断りの一覧と突き合わせる。全テスト 2,162 件（Release）、e2e 全部通った。**見ていないもの**: 実物の VS Code の補完の窓（VSIX の作り直しが要る）。**残した文法の気づき 3 つ**（`year(x)` が手で書ける、`price line has "x"` が読める、`in where`）は DESIGN §11.306 の終わり。
  - **続けて: 中だけの関数を手で書けなくした（§11.307、利用者:「内部用の関数は使えないようにして」）**。`ended`・`lineHas`・`agree`・`compared`・`differing` は `ExprParser.Inner`、ふつうの `Parse` が断り、本が書く式は `ExprParser.Made`。`in` の単位に予約語を断る。補完は値の後に `line`。§11.306 の「`price line has` が読める」は文法どおりだった。全テスト 2,168 件（Release）、e2e 全部通った。
  - **続けて: 2026-12-18 のコードレビュー（`d6ca7db`、Lab の `reviews/20261218-d6ca7db/`）の A〜D（DESIGN §11.308〜§11.311）**。Soro-Lab のセッションからの依頼。A: 書き出し（表とビューの CSV、ブック）も伏せる。本が伏せていればブックは値だけ・数式なし（`Workbook.Exported`・`HidesCells`）。B: 新しい本は上書きしない形で（`PutInPlace.Write(…, overwrite: false)`・`BookWriter.WriteNew`、拡張の `newFile.ts`）。C: フォルダの下書きはパスの順。D: Word の入れ子の番号リストの開始番号。全テスト 2,172 件（Release）、e2e 全部通った。**残したもの**: 拡張の「CSV として書き出す」の空き名選び（§11.309 の終わり）。
  - **タグの後に見ること**: Release の workflow（`VSCE_PAT` の期限は確かめていない）、macOS・Linux の VSIX の `server/soro` に実行権限があること、Marketplace の 0.4.0。入れ替えた後、ターミナルで `soro --help`。

- **2026-12-18、その次のセッション: 68 回目の試用（Lab の `trials/r68_20261218`、`F:\tmp\Logs`）。DESIGN §11.312。足した語・消した語は無い**。始めに見たこと: CI の最後の走り（`9a9dd08`）は macOS のジョブだけ赤だが、**ランナーが確保できなかった**（「The job was not acquired by Runner」: コードの失敗ではない。Windows・Ubuntu は緑）。次の push の CI で macOS を見る。利用者（19 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r68 は断り 0、check 3 つは最初から ✓、所見 0。提案 8 を実物のログで試してから決めた（表は DESIGN）。
  - **入れたもの**: (1) **SR283 がピボットの `where` を数える**（見ていなかった）。(2) **SR283 が、列の無い条件の、作った表（対・`where` の表・行の集まりの印）の写しと元の表の写しを 1 つに数える**（文は `沈黙 where NAME` も言う）。r68 は書き手の条件をピボットと `largest(沈黙 where …)` に書いて何も言われなかった: 提案 2（`rows 名前`）の本当の穴。言われたとおり `col サービス = …` ＋ `hide` にした写しは所見 0・答えは同じ。(3) **SR290（情報）: check のラベルに手で書いたデータの事実**（日付・時刻・数・長さ）。✓ がラベル全部を保証して見えるのに、check はその日付を確かめない。check 自身の閾値（式・式が読む値・読む表の列の式に書いた長さ・数・日付）は言わない。(4) 手引き: `changed` の空のセル（2 か所）、check のラベルは名前（`write` の表の 1 行）。
  - **しなかったもの**（訳は DESIGN）: `flag`（6 回目）、`rows 名前`、下書きの対の列名、推測の段落の印 `?`・「すべて」の文の所見、ラベルの `{{ }}`（3 回目）、下書きの `{_}`、overview の check を列の形で。**ページの本文の手書きの日付は今までどおり言わない**（§11.131。r68 のページは日付を全部引いていた）。
  - **読めなくなる本・答えが変わる本**: 無い。所見が増える（SR283 の文の終わりに「`where NAME` under it」）。
  - **確かめたこと**: `SixtyEighthTimeTests` 2 件、`FiftyNinthTimeTests` の文面 1 か所。全テスト 2,174 件が Debug（名前の見張りつき）で通った。Release は 2,173 件が通り、`MadeFilesTests.A_sweep_takes_what_was_not_used…` が全体の中で 1 度落ち、単独では通った（今回触っていない一時ファイルの掃除。時刻か一時フォルダの競いに見える: 確かめていない）。**見本と Lab の試用の本（約 115 冊）を前の版と比べた**: SR283 は 111 → 132（増えた 21 件はどれも同じ字の条件の写しで、12 件は r68 と同じ形。消えたものは 0）、SR290 は r68 の 1 件だけ（r59 の 2 件は値 `窓` の閾値だったので、値と列をたどって外した）。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: 本全体を読む所見だけ）、e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）、静かな窓での速さ（所見 2 つは本を読むたびに 1 度、式の字をなめるだけ）。
  - **コミットは `e975286`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には SR283 の広がり・SR290・新しい手引きが見える。Lab の `trials/README.md` に r68 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r69）で、SR290 が出たラベルが文の側の引用に直されるか、SR283 の「`沈黙 where NAME`」が書かれるか（`flag` が 7 回目に来たら §11.294・§11.312 の訳を先に）。

- **2026-12-18、その次のセッション: 69 回目の試用（Lab の `trials/r69_20261218`、`F:\tmp\Logs`）。DESIGN §11.313。足した語・消した語は無い**。始めに見たこと: 未 push は `e975286`・`7328834` の 2、CI の最後の走り（`9a9dd08`）は macOS のランナーが確保できなかっただけ（§11.312 の回と同じ）、作業ツリーは利用者のものだけ。利用者（20 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r69 は断り 0、所見 0。提案 7 と道具の指摘 3 を、r69 の本の写しで確かめてから決めた（表は DESIGN）。
  - **入れたもの**: (1) 問いの `where` が、その表から作った表にしか無い列を言うとき、SR201 の文がそこでの問い方を言う（`source()` の列があれば `全体 where 元 = "execution" and 重さ != "Info"` まで。`Workbook.Query.cs` の `OfQuestion`・`MadeHaving`）。(2) SR283 が条件の列の作り方に `hide NAME` を添える（`flag` の 7 回目の、本当のつまずき）。
  - **しなかったもの**（訳は DESIGN）: 印の `@`、`flag`（7 回目）、`runOf`、読まなかったファイルの数、推測の印（4 回目）、「起動」の文への所見、フェンスなしのページ（4 回目）、`rename`（印の改名は列と同じ名前だと断る作り: 次に来たら名前の解決を評価器から引ける形から）、問いの手書きの時刻への案内。
  - **読めなくなる本・答えが変わる本**: 無い。問いの断りの文と SR283 の文が変わる。
  - **確かめたこと**: `SixtyNinthTimeTests` 2 件、SR283 の文を見るテスト 3 件の期待値、全テスト 2,176 件が Release と Debug（名前の見張りつき）で通った。r69 の本の写しで MCP の `soro-dev`。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: 問いの断りの文と所見の文だけ。**次は 391 から**のまま）、e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）。Lab の `trials/README.md` に r69 の行を足した（Lab の commit はしていない）。
  - **コミットは `2f76b22`**（push していない。未 push は `e975286` からの 3 と、この HANDOFF のコミット）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI には新しい断りの文と SR283 の文が見える。
  - **次の候補**: 新しい試用（r70）で、SR283 に言われた列に `hide` が付くか、作った表の列の問いが一度で通るか。`rename` が 2 回目に来たら §11.313 の表を先に。

- **2026-12-18、その次のセッション: 70 回目の試用（Lab の `trials/r70_20261218`、`F:\tmp\Logs`）。DESIGN §11.314。足した語・消した語は無い**。始めに見たこと: 未 push は無い（`96263e7` まで）、CI の最後の走り（`9a9dd08`）は macOS のランナーだけ（前と同じ）、作業ツリーは利用者のものだけ。利用者（21 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r70 は断り 3（どれも 1 往復）。r69 の宿題（SR283 の `hide`）は本に書かれた（`hide 接続失敗, サービス, 完了待ち切れ`）。
  - **入れたもの**: (1) `check 429の後 "…" 式` の断りが名前を言う（SR110、`value`・`mark` と同じ文。前は SR111 がラベルを指した）。(2) **`soro_proposeBook` の edits の `rename`**（`{ "rename": "窓", "new": "起動の窓" }`: 値・印・check・表・図・fit を、宣言と式と `{{ }}` で。`復帰の窓` やラベルは変えない。同じ名前の列、`source()` が言う表、取り込んだ本の名前は断る。列は受けない）。(3) `old` が 2 回あるときの断りが `block`（1 行の `check 名前` も指せる）と `rename` を言う。手引き `write` の 5 に 2 行。
  - **しなかったもの**（訳は DESIGN）: 数字で始まる名前（単位と割れる）、`flag`（8 回目）、check の区切り `:`・`=`、`during … and` の info、推測の印（5 回目）、SR271 の文、フェンスなしのページ（5 回目）、`width` の既定。
  - **確かめたこと**: `SeventiethTimeTests` 3 件、全テスト 2,179 件が Release と Debug（名前の見張りつき）で通った。r70 の本の写しで MCP の `soro-dev`（改名 2 つと断り 3 つ）。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない）、e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない。プレビューの印の改名は同じ探し方を使うが、点の後ろを除く 1 条件が足された）。Lab の `trials/README.md` に r70 の行を足した（Lab の commit はしていない）。
  - **コミットは `173b321`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI に `rename` と新しい断りの文が見える。
  - **次の候補**: 新しい試用（r71）で `rename` が使われるか。列の改名を `rename` に足すなら、プレビューの `Rename` がページの `{{ }}` を変えない穴から。

- **2026-12-18、その次のセッション: 71 回目の試用（Lab の `trials/r71_20261218`、`F:\tmp\Logs`）。DESIGN §11.315。足した語・消した語は無い**。始めに見たこと: 未 push は `e975286` からの 6、CI の最後の走りは macOS のランナーだけ赤（前と同じ）、作業ツリーは利用者のものだけ。利用者（22 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r71 は断り 0、check 2 つと `{{ check }}` 2 つは最初から ✓。`rename` は使われなかった（要る場面が無かった）。
  - **入れたもの**: (1) **overview の「ほかが黙っている間だけ」の主張の塊を、`source()` の元の表から書く**（`pivot 稼働 from robot where 発信 = …`。塊が読む列がその表の自分の列のときだけ: `Workbook.Overview.cs` の `OwnSource`）。r71 の本に `全体 where 元 = "robot"` と `robot` の 2 つの流儀が混ざった元。(2) `max(T where C, 列)`（`largest` の形）の断りが「`max(T.列 where …)`」と書いた列で言う（前は「expected ')'」）。`count` には `countDistinct(T.列 where …)`。(3) 手引き `tasks`: `not has any (…)`（前から書ける）、集計の 3 つの形（行は表、値は列、最大の行は表と列）。
  - **しなかったもの**（訳は DESIGN）: `flag`（9 回目）、`max(T where C, 列)` を受けること（2 通り）、`runOf`（3 回目）、フェンスなしのページ（6 回目）、check の改行、overview の check の形、出来事の数、readBook の表ごとの rows。
  - **確かめたこと**: `SeventyFirstTimeTests` 2 件。r71 の本の写しで MCP の `soro-dev`（overview の新しい塊を本に足して、古い塊とピボットの行の数が同じ、check ✓）。全テスト 2,181 件が Release と Debug（名前の見張りつき）で通った。
  - **コミットは `564a624`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI に新しい overview の塊・断りの文・手引きが見える。
  - **見ていないもの**: ランダム編集（増分の作りは触っていない: overview の文とパーサーの断りだけ）、e2e・`Check-Xlsx`（拡張にも書き出しの式にも触っていない）。Lab の `trials/README.md` に r71 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r72）で、overview の塊が元の表から書かれたまま本に写されるか。`flag` が 10 回目に来たら §11.294・§11.315 の訳を先に。

- **2026-12-18、その次のセッション: 72 回目の試用（Lab の `trials/r72_20261218`、`F:\tmp\Logs`）。DESIGN §11.316。足した語・消した語は無い。集計の中の窓の意味を直した**。始めに見たこと: 未 push は `e975286` からの 8、CI の最後の走りは macOS のランナーだけ赤（前と同じ）、作業ツリーは利用者のものだけ。利用者（23 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r72 は断り 1（`old` の先頭の空白）。
  - **入れたもの**: (1) **集計の中の窓（`next`・`prev`・`cumsum`・`rank`・`last N`）は、集計の `where`・`by` が残した行に沿う**（`AlongKept`・`WindowIn`）。ピボット・問いと同じ決まり。前は表の全部の行に沿い、`max(next(robot.時刻) - robot.時刻 where 接続失敗)` が 2 分 43 秒（正しくは 1 日 9 時間）と黙って違った。r43〜r72 の試用は全部ページで問いの `show` の形を書いていた。(2) **`hide` を列ごとに**（`TableDecl.HideLines`・`HideLineOf`）: プレビューの「再び見せる」・列の削除・SR205 の場所が、名前を言う行を見る。SR283 と手引き `tasks` は「`hide NAME` on the line under it」。`flag`（10 回目）の本当の不便（`hide` の列挙が `col` から離れる）への答え。(3) **edits の `old` が本に無いとき、近い所を言う**（`BookWriter.Nearest`: 空白違いの行、1 行目の後に違う行）。(4) 手引き `tasks`: 数える側の対の行は始まりで置かれる（`last(ジョブ before this.時刻)` と `where 終了 < this.時刻`）、集計の形の `median(next(…) - … where …)`。
  - **しなかったもの**（訳は DESIGN）: `flag`（10 回目、語は足さない）、`after 稼働 at 正常終了`（`at` の条件と 2 通りに読める）・`after run of`（`runOf` 4 回目）、`started before`・`ended before`、`marks`、ガイドの短い版、LiteDB、下書きの `{_}`、overview の起動の数。
  - **答えが変わる本**: 集計の中に窓があり `where` か `by` を持つ式。見本と Lab の試用の本には無かった（Select-String で見た）。
  - **確かめたこと**: `SeventySecondTimeTests` 3 件、`GridEditorTests` に `hide` の 2 行、SR283 の文のテスト 4 件の期待値。全テスト 2,184 件が Debug（名前の見張りつき）と Release で通った。r72 の本の写しで CLI（集計の形が問いの形と同じ数）。手引き `write` は 64,000 字の上限の際（足した文を縮めて収めた）。
  - **見ていないもの**: ランダム編集は回した: 391〜396（81 件 × 6 回 × 24 手、Debug）は全部一致、**次は 397 から**（46 分かかった。**訳は Debug で回したこと**: 前の回（355〜390、22〜23 分）はどれも Release。静かな窓で測った（2026-12-19）: 391 の 1 回は Release で §11.316 の前 243 秒・後 213 秒（本ごとの時間も同じ: many rows は 20・15・15 秒）、Debug は 273 秒。重いのは many rows の Debug だけで、392〜396 は Debug 1,198 秒・Release 362 秒（3.3 倍。394・396 は 1 本 100〜150 秒）。Debug の名前の見張りが行ごとに計算し直す分と読める。**深い回は Release で回す**: `dotnet test Soro.Tests -c Release --filter FullyQualifiedName~RandomEditTests`）。`ScalingProbeTests`（集計の中の窓は、`this.` を読まなければ `OfGroup` で 1 度。読む式は行ごとに数える行を並べ直す）、e2e（プレビューの `hide` の行の直しは単体テストだけ）、`Check-Xlsx`（窓は前から値で書く）。
  - **コミットは `13ecc79`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI に新しい窓の決まり・`hide` の文・`old` の断り・手引きが見える。Lab の `trials/README.md` に r72 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r73）で、ページの間隔が集計の形で書かれるか、`hide` が `col` の下に書かれるか。ランダム編集の次は 397 から。
- **~~次のセッションの仕事~~ 作った（下の「2026-12-19: データベースのファイルを表のフォルダとして読む」）。以下は作る前の記録（2026-12-19 利用者が決めた）: データベースのファイルを表のフォルダとして読む。SQLite を先に、LiteDB v5 を同じ形の 2 つ目に**。利用者の問い「.db は簡単に読めるように実装できるの？使いやすい形になる？UiPath 以外の製品ログにも有益？」に答えた結果、利用者が「次のセッションで取り組む」。**まず設計（DESIGN に節を立て、書き方・場所・所見を決める）、それから実装**。
  - **確かめたこと（2026-12-19、スクラッチの試し。製品のコードには何も足していない）**: `F:\tmp\Logs\execution_log_data` に 2 つ。`….v5.db`（48 KB）は LiteDB 5.0.21 の `ReadOnly=true` で開け、コレクションは `LogMessage`（**0 件**）と `ShrinkCounter`（1 件、`{"_id":…,"Data":64}`）。`….db`（8 KB）は LiteDB 5 が「valid LiteDB database format でない」と断る（LiteDB 4 の形式と読める。5 の変換は書き込むので使わない）。`LogMessage` と空なことから、**Orchestrator に送れていないログの待ち行列**と読んでいる（製品の資料では確かめていない）: ふだんの中身は `*_Execution.log` にあり、`.db` に残るのは送れなかった間の分だけ。**UiPath の `.db` の値打ちは低め**、だから LiteDB だけを先には作らない。
  - **SQLite を先にする訳**: テクサポの案件で当たるのは SQLite がずっと多い（ブラウザの履歴、Windows と多くのデスクトップアプリの状態、モバイル）。LiteDB は .NET の一部のアプリだけ。
  - **形の案（決めていない。設計で決める）**: xlsx・zip と同じ「入れ物はフォルダ」（`Tools/Packed.cs`・`Tools/Sheets.cs` の作り）。`table 未送信 from "execution_log_data/*.db/LogMessage"`、`from "History/urls"`（SQLite の表）。読むときに `MadeFiles.Root` へ一度だけ書き出し（動いている製品がファイルを掴んでいても写してから読む）、読み手はふつうのファイルとして読む（熱い道を触らない）。LiteDB の文書は JSON 行として今の読み手へ（辞書の見分け、`each`）。SQLite は列の型を持つので CSV へ（BLOB・日時の数の扱いを決める: Unix 時刻・Chrome の 1601 年起点のマイクロ秒など）。行の場所は行番号でなく、SQLite は `rowid`、LiteDB は `_id`（`….db/LogMessage:6b1b…`）: `Workbook.PlaceLine` ほか場所を言う所すべてと、拠りどころ（`Evidence`）・`at` の問いがそれを言えるか。`soro_inspectFile` はフォルダの中の `.db` を「読まなかった」と言う代わりに表・コレクションと件数を言い、表ごとに `from` を勧める。SQLite のファイルか LiteDB かは中身の頭で見分ける（拡張子 `.db`・`.sqlite`・無しもある）。パスワードつき・WAL の残り（`-wal` の写しも要る）・LiteDB v4 は断るか読むかを決める。
  - **依存**: SQLite は `Microsoft.Data.Sqlite`（MIT）＋ネイティブの e_sqlite3（RID ごと。SkiaSharp と同じ種類の重さ: `release.yml` の 8 つの RID で成果物に入ることを見る）。LiteDB は `LiteDB` 5.0.21（MIT、マネージドだけ）。足したら `THIRD-PARTY-NOTICES.md`。スクラッチの試しは `%TEMP%\claude\…\scratchpad\dbprobe`（消えてよい）。
  - 試用: 作ったら、SQLite を含む実物のフォルダで試す（Soro-Lab のキットにするのは Lab のセッション）。こちらが勧めた「次の試用は、ジョブが数百件あり失敗が混ざった実行ログで」も残っている（利用者はまだ決めていない）。

- **2026-12-19: データベースのファイルを表のフォルダとして読む（DESIGN §11.317）。足した語・消した語は無い（パスの書き方だけ）**。始めに見たこと: CI の最後の走り（`9a9dd08` の後の `50297261999`）は macOS のジョブが cancelled（ランナー。Windows・Ubuntu・拡張は緑）、未 push は 14、作業ツリーは利用者のものだけ（`samples/scenarios/work.soro` ほか: 触っていない）、Lab の `feedback/open/` は F0018 だけ。
  - **入れたもの**: SQLite（`from "History/urls"`、`from "*/state.db/jobs"`、`from one.sqlite/jobs`）と LiteDB 5（`from "queue.v5.db/LogMessage"`）。見分けは中身の頭（§11.105 の `Workbook.Database`。LiteDB 4 は `"LiteDB 4"` を返し、断る）。`Tools/Databases.cs`: 元のファイルは開かず、`-wal`・`-log` と一緒に写して写しを開き、名指された表を `Packed.Unpacked` のフォルダへ CSV（SQLite）か JSON の行（LiteDB）で一度だけ書く。写しのフォルダのハッシュに `-wal`・`-log` の長さと時刻（`Packed.Unpacked(archive, with)`）。場所は rowid（`Sheets.Layout.Places`、`.read` の頭の語 `table`）、ビュー・WITHOUT ROWID・int に収まらない rowid は 1 からの番号、LiteDB は JSON の行の場所。`Packed.Into` はパスの途中のファイルの頭を見る（拡張子の無い `History`）、`GlobFiles` はパターンが拾ったデータベースを入れ物に。引用符なしの `app.db/events` は `BookParser` の `IsFile`。空のコレクションは `WithoutFiles`（`table tray?` と同じ: 0 行、列は型の行）。`Databases.Holds`・`Packed.NotWritten`（editRows とプレビューの断り）、`formula()` は `Layout.Sheet` だけ、`ext()` は空。inspect は表の一覧・行の数・表ごとの下書き、フォルダの答えに「Databases, in no table below」。拡張の見張りに `db,db3,sqlite,sqlite3,db-wal,sqlite-wal`。
  - **依存を足した**: `Microsoft.Data.Sqlite` 11.0.1（SQLitePCLRaw 3.0.5、ネイティブは `SQLite` 3.53.4 のパッケージ: 8 つの RID のネイティブが入っていることを NuGet のフォルダで見た）、`LiteDB` 5.0.21。`THIRD-PARTY-NOTICES.md`（パッケージは数え直して 56）、`docs/SECURITY-REVIEW.md` の「Files Soro reads」。
  - **読めなくなる本・答えが変わる本**: データベースを `from` に書いていた本は、断り（SR223）から表になる（表が 2 つ以上なら名前を言えと断る）。フォルダの inspect が「Not read … (SQLite database)」と言っていた所は「Databases, in no table below」に。LiteDB 4 は今までどおり断る（文が変わる）。
  - **手引き**: `write` の 3.1 に 1 行（上限のため xlsx・zip・widths の言い回しを詰めた: `write` は 64,000 字の際のまま）、`tasks` の「Logs sent packed」の段に 1 文、`soro_inspectFile` の説明。
  - **確かめたこと**: `DatabasesTests` 7 件（rowid の場所と消した行、セルの値（NULL・改行・実数・BLOB）、ビューと WITHOUT ROWID、表の名前の断り、パターン、WAL の行と元のファイルの時刻、LiteDB 5 と空のコレクション、LiteDB 4 の断り、inspect、書かない）。古い断りを見ていたテスト 4 件の期待値。全テスト 2,191 件が Release（手引きの長さの 1 件は直した後に回し直した）と Debug（名前の見張りつき）で通った。e2e（`-Build`）は全部通った。`npm run build`・`npm run unit`（16 件）。実物の LiteDB 5（`F:\tmp\Logs\execution_log_data`）で CLI の inspect（フォルダとファイル）と、空の `LogMessage` を読む本。
  - **見ていないもの**: 実物の SQLite（ブラウザの履歴など。利用者の個人のデータなので、こちらからは開いていない: 試用で）、VS Code の画面、macOS・Linux でネイティブの e_sqlite3 が読み込まれること（CI のテストで見える）、配布の形（VSIX・zip）に `e_sqlite3` と `LiteDB.dll` が入ること、大きなデータベース（写しと全部の表を書く inspect の時間）、拡張子の無いデータベースを VS Code が見張ること（見張りはパターンの拡張子だけ）、ランダム編集（増分の作りは触っていない: 読み手の前で CSV にするだけ）。
  - **しなかったこと**（訳は DESIGN）: 1601 年起点のマイクロ秒（Chrome の時刻）、SQL を書くこと、LiteDB 4、暗号化、ほかのデータベース。
  - **コミットは `d8ef00b`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI にデータベースの読み方・新しい手引き・inspect の説明が見える。
  - **続けて（同じセッション、利用者:「足して」）**: 引用符なしで書ける名前と VS Code の見張りに、SQLite のほかの拡張子（`.s3db`・`.sl3`・`.sqlitedb`・`.vscdb`）を足した。一覧は `Databases.Endings` の 1 か所（拡張は `extension.ts` の `dataFiles` に同じ一覧）。全テスト 2,191 件が Release で通った、`npm run build` も。拡張子の無いもの（Chrome の `History`）は今も引用符が要り、VS Code は見張らない。
  - **次の候補**: 実物の SQLite を含む案件のフォルダで試用（Soro-Lab のセッションがキットに）。試用で Chrome の時刻が出たら、1601 年起点の読み方（`: datetime webkit` の形）を §11.165 の `unix` に並べて考える。

- **2026-12-19、その次のセッション: 73 回目の試用（Lab の `trials/r73_20261219`、NVIDIA の nvtopps のログと SQLite。DESIGN §11.318）と、文章の書き方を `md` に（§11.319）**。始めに見たこと: CI の最後の走りは macOS のランナーだけ cancelled（前と同じ）、未 push は `c369012` までの 16、作業ツリーは利用者のものだけ。利用者（24 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。
  - **§11.318（`3f79b1d`）**: format の `{x:level}` が後ろの `:`・`!` を 1 つ読む（後ろに文字を書く format だけ）、inspect が `[HH:mm:ss.fff yyyy/MM/dd]` を見つけて format と `[{発信}]:` を書く（フォルダの下書きにも表が出る）、`int()`、`: datetime unixus`（inspect も。名前が id の列は時刻と推さない）、自分の `hide` のある「表から作った表」も元の `hide` を継ぐ、SQLite の文字の終わりの NUL を除く（GPU エラーの表が「バイナリ」で読めなかった）、SR268 の文を 3 通りに（しきい値は本の値）・`か所`・`台`、`changed` の手引きの文、`ROW.time` と `time` の列の 1 文。`MadeFiles.Version` 7・`Packed.Version` 3。全テスト 2,198 件が Release と Debug で通った。
  - **§11.319（利用者の案、途中で 3 度の問い）**: フェンス（```` ```md ```` 〜 ```` ``` ````）を廃し、文章は `md` の行と 2 つ深い字下げ、ページは `page 名前` の下の字下げ（`md` は書かない）。`md 名前` にしなかった訳と、終わりの区切り（字下げ）の訳は DESIGN。ページの `note` は無くなった。補完は `md` が語の候補に（バッククォートで開く補完は消した）、色付けは `begin`/`while`。**変換の道具**（スクラッチの `ToMd.ps1`、消えてよい）でテスト・見本・手引き・e2e のフェンスを書き換え、残りは手で。**最初の変換は `page X` を `md X` にしていた**（決める前に書いた道具）: `md 名前` はそれまで無かったので、正規表現で `page` に戻した。
  - **確かめたこと**: 全テスト（Release）が `samples/scenarios/work.soro` の 1 件を除いて通った（その本の**利用者の未コミットの行**にフェンスがあり読めない。コミット済みの版にはフェンスは無い。触っていない: 利用者が `md` に書き直すか、その行を消す）。Debug（名前の見張り）も同じ 1 件だけ（2,198 件が通った）。e2e（`-Build`）は 49 項目すべて通った。**`-Build` は Soro.Lsp の Debug ビルドを使い、作り直さない**: Release だけ作って回すと古いサーバーで落ちる（この回 2 度）。`npm run build`・`npm run unit`。
  - **テストの回し方の注意（この回で踏んだ）**: `dotnet test … | Select -First N` は、読むのをやめた後も testhost を走らせたままにし、次のビルドが DLL をコピーできなくなる（2 度）。出力はファイルに書いてから読む。pwsh で自前の関数に `R` と名付けると別名 `r`（Invoke-History）が先に当たる（メモリの注意どおり）。
  - **見ていないもの**: VS Code の画面での色付け（`while` の後方参照と、表の下の `md` の中身が Markdown として読まれること。JSON は読めることだけ見た）、VSIX の作り直し、ランダム編集（文の切り方を変えた: 次は 397 から。**深い回を Release で回すのが次の仕事の 1 つ**）、`Check-Xlsx`（書き出しの式は触っていない）、Soro-Lab の `kits/` の文（フェンスの古い書き方が残る: Lab のセッションの仕事）。
  - **コミットは `3f79b1d`（§11.318）・`37b5fcf`（§11.319）・`a8d9c32`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと、AI に `md`・`page` の新しい書き方と手引きが見える。Lab の `trials/README.md` に r73 の行を足した（Lab の commit はしていない）。
  - **次の候補**: ランダム編集の深い回（文の切り方の変更の見張り）、新しい試用（r74）で `md`・`page` の字下げが手引きどおりに書かれるか。

- **2026-12-19、その次のセッション: 文法の見直し（試用なしの回。DESIGN §11.320）**。始めに見たこと: CI の最後の走りは macOS のランナーだけ cancelled（前と同じ）、未 push は `e4ee044` まで、作業ツリーは利用者のものだけ、新しい試用（r74）は無い、Lab の `feedback/open/` は F0018 だけ。利用者（25 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。手引き `write` を頭から読み、§11.293 の後に増えた書き方との食い違いを 3 つ、1 つの綴りに揃えた: **`A = ""` を断り `is empty` に**（`=` は `""` と空のセルを同じとするので 2 通りだった）、**`weekend Sat, Sun`**（`.weekday` の綴りだけ。一覧は `Workbook.Weekdays` の 1 つ）、**問いの `lines 120 to 160`**（`..` は `to` を言って断る）。見て変えなかったもの（`note` と `md`、`except` と `exclude`、`bins` と `every`）は DESIGN に。CHANGELOG の 0.4.0 に §11.319（`md`）と §11.320 の行を足した（§11.319 は書かれていなかった）。
  - **確かめたこと**: ランダム編集 397〜402（§11.319 の文の切り方の見張り。Release、81 件 × 6 回 × 24 手 = 486 回、21 分）は全部一致。**次は 403 から**。全テスト 2,204 件が Release と Debug で通った（どちらも利用者の未コミットの `samples/scenarios/work.soro` の 1 件を除く。Debug では `IncrementalBookTests.What_a_version_given_up_made_to_the_end_is_taken_by_the_next` が 1 度落ち、単独で回すと通った: 見捨てた計算の時間に頼るテストで、全テストの負荷の下でだけ。直していない）。CLI で `lines 1..3` の断りと `= ""` の断りの文を見た。**見ていないもの**: e2e（拡張は補完の曜日の綴りだけ変わった）、`Check-Xlsx`（`NETWORKDAYS.INTL` の印は同じ一覧から作る: 綴りだけの変更）、VSIX。コミットは `94ee87a`（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと新しい手引きが見える。
  - **続けて（同じセッション、利用者:「続けて」）: 場所は式でも問いでも引用符の中（DESIGN §11.321）**。問いは場所を裸でも引用符つきでも読み、式は引用符つきだけだった（手引きが 2 つの決まりを教え、`at "…"` は誤りだった）。いまは `全体 at "Agent.log:120"`、`after "…"`、`around "…" within 30s`、`during "…" to "…"`。裸は式でも問いでも「a place is written in quotes, as a text: "…"」（`Lexer.PlaceBefore`）。本の行の `mark at FILE:LINE` と `from` は裸のまま（ファイルの名前と同じ扱い）。答え・所見・overview が書いて渡す問いも引用符つきに。テスト 18 件の問いを直し、`OneWayOfWritingTests` に 1 件。全テスト 2,205 件が Release と Debug で通った（`work.soro` の 1 件を除く）。e2e は回していない（拡張は補完の説明の 1 文だけ）。
- **2026-12-19、その次のセッション: 日・週・月は語で切る（試用なしの回。DESIGN §11.322、`985fe4f`）**。始めに見たこと: CI の最後の走りは macOS のランナーだけ cancelled（前と同じ）、未 push は `8bbb9d2` まで、作業ツリーは利用者のものだけ、新しい試用（r74）は無い、Lab の `feedback/open/` は F0018 だけ。利用者（26 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい」。手引き `write` を頭から読み、候補を CLI で確かめた。**直したもの**: 時刻を日ごとに束ねる書き方が 3 つ（`時刻.date every day`、`floor(時刻, 1d) every 1d`、`floor(時刻, 24h) every 24h`）あった → 時刻を `floor`・`ceil`・`round` で切る刻みは 1 日より短いものだけ、1 日以上は `.date`・`.week`・`.yearMonth` と `every day`・`week`・`month`（SR303・SR241 がその書き方を言う。日付の列の `every 7d` が、それ自体断られる `floor(時刻, 7d)` を勧めていた文も直った）。長さ（timespan）は 1 日でも切れる。手引き `write` の 4 章（`floor` の文、演算子の強さに `has`・`in (…)`・`in UNIT`・`^` を足した）。**`write` は上限の際**（1 度 64,052 字で落ち、縮めた）。**見て変えなかったもの**（`use` の引用符、`round` の桁と `floor` の刻み、`mark at "鍵"`）は DESIGN §11.322 の終わり。
  - **確かめたこと**: 全テスト 2,206 件が Release と Debug（名前の見張りつき）で通った（どちらも利用者の未コミットの `samples/scenarios/work.soro` の 1 件を除く。Debug の 1 回目は手引きの長さで 1 件落ち、縮めた後に該当の組を Debug・Release で回した）。`FloorTests` に 1 件。**見ていないもの**: ランダム編集（増分の作りは触っていない: 関数の断りとピボットの所見の文だけ。**次は 403 から**のまま）、e2e（拡張には触っていない）、`Check-Xlsx`（1 日以上で時刻を切る式は無くなるだけ）。CHANGELOG の 0.4.0 に 1 項目（`editors/vscode/CHANGELOG.md` にも写した）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと新しい手引きが見える。
  - **次の候補**: 新しい試用（r74）で `md`・`page` の字下げ、引用符の場所、`.date every day` が手引きどおりに書かれるか。

- **2026-12-19、その次のセッション: 74 回目の試用（Lab の `trials/r74_20261219`、NVIDIA の nvtopps のログと SQLite、Windows の再起動の CSV）。DESIGN §11.323。足した語・消した語は無い**。始めに見たこと: CI の最後の走りは macOS のランナーだけ cancelled（前と同じ）、未 push は `af06c0f` まで、作業ツリーは利用者のものだけ。利用者（27 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r74 は `md`・`page` の字下げを手引きどおりに書き、ページの check 8 つは ✓。
  - **入れたもの**: (1) **終わっていない行（`end next` の最後の行など）の `after` は SR303**（前は全部の行で偽: `count(… after last(起動))` が 0、check が成り立った）。文は `during ROW` を言う（提案 C の `since` の代わり。`during` が前から「始まりから」を言える）。(2) **不具合: 行を並べる問いの `A not has any (…)` が SyntaxException**（`has any` の語ごとの数の正規表現が `not` を列と取り違えた。CLI は処理されない例外で落ちた）。`not` の下では語ごとの数を言わない（`UnderNot`）。(3) inspect の無いパスに、いちばん近いあるフォルダの中身を近い名前の順に（CLI の `soro inspect` も）。(4) 「One folder」の助言が名前つきの `folder` の下のパスを数えない・本の横のファイルも読む本には名前つきの形を勧める。(5) 名前なしの `hide` の断りが上の列の名前を言う。
  - **しなかったもの**（訳は DESIGN）: `flag`（11 回目）、`md "…"`、`since`、`from nv "…"` の語順、check の窓を文に、SR268 の「1 行だけ」、SR270 の「10 分」（§11.279 の除外のまま）、長いピボットのページへの一言。
  - **利用者に聞くもの**: `.evtx` を直接読む（指摘 5）。案は DESIGN §11.323 の終わり（Windows の `EventLogReader` か、形式を自前で読むか）。製品の向きに関わるので作っていない。
  - **答えが変わる本**: 終わっていない行の `after` を書いていた本（0 → 誤り）。見本と Lab の試用の本には無かった。
  - **確かめたこと**: 全テスト 2,210 件が Release と Debug で通った（`work.soro` の 1 件を除く）。**見ていないもの**: ランダム編集（**次は 403 から**のまま）、e2e・`Check-Xlsx`。
  - **コミットは `c4da27a`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと、AI に新しい断りの文と手引きが見える。Lab の `trials/README.md` に r74 の行を足した（Lab の commit はしていない）。
  - **次の候補**: ~~`.evtx` の向き~~（下で作った）、新しい試用（r75）、ランダム編集の深い回（403 から、Release）。

- **2026-12-19、同じセッションの続き: Windows のイベントログ（`.evtx`）を、その事象の表として読む（DESIGN §11.324）**。利用者:「作る方がユーザーは便利だろう。どちらで作る方が良い？」→ 自前で読む形を勧め（Windows の読み手は読む機械のプログラムでメッセージを組み立て、機械で答えが変わる。Windows だけ）、「自前で読む形で進めて」。
  - **入れたもの**: `Tools/Evtx.cs`（EVTX のチャンクとバイナリ XML を自前で読む。依存なし）。`.gz` と同じ「中身が 1 つの表であるファイル」として `Packed` に（`from System.evtx`、パターン、zip の中）。CSV と行の場所（事象の番号、`System.evtx:26240`）を `Packed.Unpacked` に書く。列は Get-WinEvent の名前、`Level` は `level()` の名前（Info・Warn・Error・Fatal・Trace）、事象の値は名前で。inspect は種類（ProviderName と Id）ごとに埋める列を言う。読めないレコードは SR291。問いの `TABLE at "FILE:N"` が、シート・データベース・イベントログの行の値を言う（前は「has no line」: データベースでも同じだった）。`Packed.Version` 4。手引き `write` の 3.1 の 1 行（データベースの行とまとめた。上限の際: 64,000 字ぎりぎりに縮めた）、`tasks` のイベントログの段（CSV に書き出す手順を置き換えた）、`.db` の古い 1 文。拡張の見張りに `evtx`。
  - **確かめたこと**: この機械の実物のログ 5 つ（`wevtutil epl` で書き出した System・Application・Setup・Windows PowerShell・Kernel-PnP）を `Get-WinEvent -Path` の `ToXml()` と、全部の事象の全部の列で突き合わせて一致（スクラッチの `evtx\Compare.ps1`）。`EvtxTests` 6 件（バイトから組み立てたログ）。全テスト 2,216 件が Release と Debug で通った（`work.soro` の 1 件を除く）。`npm run build` は通った。
  - **e2e は回せなかった**: VS Code の更新が今日 11:53 に用意され（`Microsoft VS Code\5333c1dd67`）再起動を待っていて、`tools/Test-Extension.ps1` の VS Code が 30 秒で終了コード 1 で閉じ、ログも結果も残さない。拡張の変更は見張りのパターンの 1 語だけ。**VS Code を再起動して更新が入った後に、e2e を回す**。
  - **見ていないもの**: Security のログ（管理者でないと書き出せない）、数百 MB のログ（全部の事象をメモリに置いてから CSV にする）、macOS・Linux（CI で見える）、VS Code の画面、ランダム編集（増分の作りは触っていない）。実物のログはテストに入れない（機械名・SID）。
  - **コミットは `38a7f3d`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `.evtx` の読み方と手引きが見える。
  - **その後（利用者が VS Code を閉じて更新が入った後）**: e2e（`-Build`）は全部通った（ALL PASSED）。
  - **ランダム編集 403〜408 で前からの遅さを見つけた（同じセッションで直した: DESIGN §11.325。下の記録は直す前のもの）**: `samples/tour/trends.soro` の `disk` の 405 番が、13 手目で終わらない（20 分待って止めた）。要る手順は 4 と 13 だけ（`SORO_FUZZ_ONLY=4,13`、`SORO_FUZZ_FROM=405`、フィルタ `FullyQualifiedName~RandomEditTests&DisplayName~trends&DisplayName~disk`）: `sales-2025-2026.csv` の見出しで `region`↔`qty`、`id`↔`product` を入れ替える。すると `pivot byProduct`（`rows product`・`across region`）が 4,604 行 × 530 列 = 240 万セルになり、チャンクごとの組み合わせが `MaxLocalGroups` を越えて小計（`PivotGroups.TotalsNow` が null）が作れず、全セルが `Aggregate` の `pivot.Rows` → `OverRows` → `AggregateOver` の道を 1 つずつ通る（`amount` は全行が誤り）。CLI でも同じ見出しの写しで 3 分を越えた。**`af06c0f`（今日の変更の前）でも同じ所で止まる**ことを確かめた（`git checkout af06c0f -- Soro.Core Soro.Tests` で回して戻した）。**次に見ること**: 空のセルの多い大きなピボットで、小計が作れないときに空のセルを 1 つずつ数えない道（行の側から、行のあるセルだけを数える）か、セルの数の上限（`MaxPivotColumns` は列だけ、セルの数は見ていない）。405 番を飛ばして 406〜411（81 件 × 6 回 × 24 手 = 486 回、Release、23 分）を回し、全部一致した。403・404 は全部の本で一致、405 は `trends` の `disk` 以外は止める前に一致したものだけ。
  - **直した（DESIGN §11.325）**: 訳はピボットの作りではなく、0 行の和（空のセル）の単位を探す所だった。「列の最初の数の単位」を空のセルごとに列の頭から探し、数のない列では毎回最後まで読んでいた（240 万セル × 4,604 行）。列ごとに 1 度だけ探して覚える（`Workbook.FirstUnit`）。CLI の `check`: 元の写しで 3 分以上 → 6 秒。ランダム編集 405 は 3 通りとも一致（13 手目 6〜9 秒）、深い回 412〜417（486 回、24 分）は全部一致。**次は 418 から**。テスト `SeventyFourthTimeTests.A_pivot_of_many_empty_cells_…`（直す前 55 秒で落ちることを見た）。全テスト 2,217 件が Release と Debug で通った。**道具の注意**: 直す前の版を `git stash push Soro.Core/Workbook.Eval.cs` で試したあと、`dotnet test --no-build` は古い組み立てのまま走る（この回 1 度、古いコードで 10 分回した）。戻したら組み立て直す。

- **2026-12-19、その次のセッション: 75 回目の試用（Lab の `trials/r75_20261219`、nvtopps のログと SQLite）。DESIGN §11.326。足した語・消した語は無い**。始めに見たこと: CI の最後の走りは macOS のランナーだけ（前と同じ）、未 push は `b9b0a45` まで、作業ツリーは利用者のものだけ（`samples/scenarios/work.soro` ほか: 触っていない）。利用者（28 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r75 は断り 1、問いの失敗 2。
  - **入れたもの**: (1) **不具合: 問いの `稼働 where 停止 is empty` が断られた**（`Workbook.UnknownNames` が対の端の名前を知らず、隠れた列を並べた）。(2) **SR292**（ページの `count(T …) / count(対かピボット)`: ならした数で、どの行もそうとは言っていない。列と `only` の書き方を言う。r75 の本で、その書き方だと 5 行が 33 回・0 行と 10 行が 1 回ずつ）。(3) **SR261 を `time` の数の列にも**（db の `unixms`。`Workbook.TimesOutOfOrder`、ファイルが 1 つなら「files are read」を言わない）。(4) overview の同じ沈黙の書き手を 1 行に（45 行 → 12 行）。(5) SR268 が「1 回につき」「1 件ごと」を数えない。(6) `md "…"` の断りがページを言わず、文字の置き場所を言う。手引き `tasks`: 列＋表の下の `mark where 列` で名前 1 つ、`during A to last(稼働).開始`。
  - **しなかったもの**（訳は DESIGN）: `flag`（12 回目）、印の名前を元の表の行の条件に（G3: 名前が場所で 2 つの意味になる。作りは調べた）、`per`、「毎回」の語の所見、推測の印 `- ?`、使わない chart の所見、`time` で並べること。
  - **確かめたこと**: `SeventyFifthTimeTests` 5 件。全テスト 2,223 件が Release と Debug（名前の見張りつき）で通った（どちらも利用者の未コミットの `work.soro` の 1 件を除く）。r75 の本の写しで MCP の `soro-dev` と CLI。
  - ランダム編集 418〜423（81 件 × 6 回 × 24 手 = 486 回、Release、20 分）は全部一致。**次は 424 から**。
  - **コミットは `4433b50`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に SR292 と新しい手引きが見える。Lab の `trials/README.md` に r75 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r76）で SR292 の勧めどおりに対の列と `only` が書かれるか。
  - **見ていないもの**: e2e（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。

- **2026-12-19、その次のセッション: 76 回目の試用（Lab の `trials/r76_20261219`、nvtopps のログと SQLite）。DESIGN §11.327。足した語・消した語は無い**。利用者（29 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r76 は断り 1（`md "…"`）、ページの check 4 つは ✓。
  - **入れたもの**: (1) **SR293**（情報）: `match` が「文字＋取り出す 1 か所＋文字」なら `find` の書き方を言う（`Workbook.MatchAsFind.cs`）。(2) SR207 が 1 行の表で `only(T.列)` を言う。(3) SR268 に `種類`・`種`・`通り`・`kinds`。(4) フォルダの inspect の下書きに、データベースの行と時刻のある表（行の多い順に 4 つまで）。(5) `around` の切れた答えが `rows` で切れたことと数を言う。(6) **不具合: `soro_readBook` の `rows: 0` が図で例外**。手引き `tasks`: 「例外はこの行たちだけ」は `all(T where 外れ, 例外の条件)`。
  - **しなかったもの**（訳は DESIGN）: `md "…"`（4 回目）、`hide` の 1 行化（13 回目）、`table X single`、`except`、時刻の部分の比べや式の中の窓への所見、0 だけの列の `hide`。
  - **確かめたこと**: `SeventySixthTimeTests`。全テスト（Release）2,238 件が `work.soro` の 1 件を除いて通った。r76 の本の写しと実物のフォルダで MCP の `soro-dev`。**見ていないもの**: ランダム編集（**次は 424 から**のまま。SR207 が行の数を `Note` するようになった）、e2e・`Check-Xlsx`、合成の SQLite でのフォルダの下書きのテスト。
  - **コミットは `d5ed407`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に SR293 と新しい手引きが見える。Lab の `trials/README.md` に r76 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r77）で SR293 の `find` が書かれるか、フォルダの下書きの db の表がそのまま使われるか。

- **2026-12-19、その次のセッション: 77 回目の試用（Lab の `trials/r77_20261219`、nvtopps のログと SQLite）。DESIGN §11.328。足した語・消した語は無い**。始めに見たこと: CI の最後の走りは macOS のランナーだけ（前と同じ）、未 push は `74b7d8c` まで、作業ツリーは利用者のものだけ。利用者（30 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r77 は断り 1（同じ道に別の回の本）、check 3 つとページの `{{ check }}` 4 つは ✓。r77 の `match` 2 つはどちらも SR293 の外（`\w+`・`\d+`: `find` では書けない形）。
  - **入れたもの**: (1) **不具合: SR283 が対の自前の列の条件を元の表の写しと数えた**（`起動 where ドライバ is not empty` に「`起動 where ドライバ行` と書け」: 対の行の `ドライバ行` は始まりの行の空の列で、34 行が 0 行になる勧め。`Workbook.SaysOwn`）。(2) **SR294**（情報）: `this` を読む同じ集計を、同じ表の行について 2 か所に書いたら、その表の列を勧める（列があればその名前。`Workbook.AskedAgain.cs`）。(3) ページの `{{ }}` の ⚠ から選べる名前の一覧を除く（全文は SR257。`Workbook.Short`）。手引き `tasks` の表に、ピボットの行をある行のキーで読む 1 行。
  - **しなかったもの**（訳は DESIGN）: 対の列が元の列を隠す注（§11.296 の決めた形）、`:=`・`is`（Excel の `=A1=B1` と同じ形）、`first(… by X of Y)`、`hide` の 1 行化（14 回目）、「どれも」の文への所見、db の表の空の列を隠す、同じ時刻の列を inspect が言う。
  - **答えが変わる本**: 無い。
  - **確かめたこと**: `SeventySeventhTimeTests` 3 件、`TextTests` の 1 件の期待値（⚠ の名前の一覧）。全テスト 2,241 件が Release と Debug で通った（どちらも利用者の未コミットの `work.soro` の 1 件を除く）。r77 の本の写しで CLI。見本と Lab の試用の本（最後の 30 冊）の SR294 は r59 と r77 の 2 件で、どちらも本当の写し。**見ていないもの**: ランダム編集（増分の作りは触っていない: 所見と文だけ。**次は 424 から**のまま）、e2e・`Check-Xlsx`。
  - **コミットは `4562e4c`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に SR294 と新しい手引きが見える。Lab の `trials/README.md` に r77 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r78）で、`this` を読む式が列に置かれるか。
  - **次のセッションの仕事（2026-12-19 利用者が決めた）: 同じログ（`C:\ProgramData\NVIDIA Corporation\nvtopps` の `nvtopps.log` と `nvtopps.db3`）を、こちらが自分で Soro（MCP の `soro`）で分析して、使い心地を確かめる**。試用の回と同じ入口から: 以前の本（r73〜r77、`~\nvtopps-analysis\`）を見ず、`soro_readGuide` の `tasks:logs`・`tasks:logs2`・`write:logs` を読み、`soro_inspectFile` のフォルダの下書きから始めて、ページつきの本を書き上げる。本はスクラッチか Lab の新しい `trials/rNN_…/` に置く（ログの機械の情報を含むので Soro の repo には入れない）。書きながら、つまずき・遠回り・断り・所見の当たり外れ・手引きで見つからなかったことをその場で控え、終わったら試用と同じ形のフィードバック（Lab の `trials/` の `feedback.md` の形）にまとめる。それから、いつもどおり 1 つずつ吟味して、入れるべきものを入れる（§11.328 までの決定と、利用者の方針「一貫した使いやすい文法、実装コストと移行コストは数えない」）。始める前に `/mcp` で `soro` がつなぎ直されていること（SR294 が見える版、`4562e4c` 以降）を確かめる。 → **済み（下の 2026-12-19 の 78 回目）**

- **2026-12-19、その次のセッション: 開発のセッション自身が同じログを読んだ（Lab の `trials/r78_20261219-self`、DESIGN §11.329）**。始めに見たこと: CI の最後の走りは macOS のランナーだけ cancelled（前と同じ）、未 push は `264017e` まで、作業ツリーは利用者のものだけ、Lab の `feedback/open/` は F0018 だけ。上の「次のセッションの仕事」をそのとおりに: 以前の本を見ず、`tasks:logs`・`tasks:logs2`・`write:logs` を読み、フォルダの inspect の下書きから、ページつきの本を書き上げた（`{{ check }}` 4 つ ✓、所見 0）。つまずきを控え、Lab に `feedback.md` と本を置き、1 つずつ吟味して直した。
  - **いちばん重いもの: 黙って 9 時間ずれる不具合**。既にある本の余白に `zone local` を足すと、SR228・SR269 は消えるのに、db の `unixms`・`unixus` の列（と `zzz` の書き方の列）は UTC のまま。列のセルを使い回す判定 `GreenOf` が型を `ToString()`（`datetime` としか言わない）で比べ、型の持つ zone を見ていなかった。`c.Type.Unix`・`c.Type.Written` を足した。ログとデータベースの時刻を突き合わせて初めて気づいた: 試用の回（r73〜r77）は毎回新しく書いた本なので出なかったと読める。**増分の判定に型の中身を足すときは、`ColType.ToString()` に頼らない**。
  - ほかに直したもの: `show …, at during …` が断られた（見せる列の `at` の後ろを名前と読んでいた）、問いの部品の順を誤りの文に、行の尋ねない所の `next`・`prev` の誤りの文、`shape` が 0x なしの HRESULT（`8007007e`・`C0000005`）を `<hex>` に（数字が文字より多い 8〜15 字だけ: `abc1234def` は今までどおり）、`show` を書いた表の見せない列は 8 つの名前まで。しなかったもの: db の数の列の桁区切り、下書きの `zone`（訳は DESIGN）。
  - **確かめたこと**: `SeventyEighthTimeTests` 4 件（直す前の版で 3 件が落ちることを見た）、`EditsOfEachKindTests.A_zone_at_the_margin_moves_the_times_counted_from_1970`（直す前は 3 通りとも落ちた）、`GrammarReviewTests` の `shape`。全テスト 2,248 件が Release と Debug で通った（どちらも利用者の未コミットの `work.soro` の 1 件を除く）。**見ていないもの**: ランダム編集（**次は 424 から**のまま。増分の判定を 1 つ足したので、次の深い回で見る）、e2e・`Check-Xlsx`（拡張と書き出しの式は触っていない）、`shape` の速さ（正規表現を 1 つ足した: 熱い道。静かな窓で `Soro.Bench` を）。
  - **使ってみての感想**（利用者の問い「使いたい道具になったか」への材料）: 下書き → overview → `pair` と `during this` の列 → `{{ check }}` の流れは、手引きどおりで迷わなかった。断りや所見の文は、ほとんどが 1 往復で直る。欠けていたのは「既にある本を書き換えたときに、新しく書いた本と同じ答えになるか」で、ランダム編集は余白の `zone` と unix の列の組み合わせを作っていない（`RandomEditTests` に足すかは次の候補）。
  - **コミットは `ef5df73`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと AI に直した版が見える。Lab の `trials/r78_20261219-self/` と `trials/README.md` の行を足した（Lab の commit はしていない）。
  - **続けて（同じセッション）: ランダム編集に余白の `zone` の手を足した**（DESIGN §11.329 の終わり）。合成の本 `ManyRows` に `unixms` と `zzz` の列、本の編集に「余白の `zone` を足す・変える・消す」（6%）。修正を外した版で 424〜429 の `many rows` が 3 通りとも 14 手目（`zone -05:00`）で食い違い、直した版で 424〜429（81 件 × 6 回 × 24 手、20 分）は全部一致。**次は 430 から**。合成の本が変わったので、番号ごとの手順は前の回と違う。
  - **次の候補**: 静かな窓で `shape` の速さ（`Soro.Bench`）、新しい試用（r79）、e2e・`Check-Xlsx`（この回は回していない）。

- **2026-12-19、その次のセッション: 検証と小さな直し（DESIGN §11.330、`3491b10`）。試用なしの回**。始めに見たこと: CI の最後の走りは macOS のランナーだけ（前と同じ）、未 push は `e975286` からの 40 ほど、新しい試用（r79）は無い、Lab の `feedback/open/` は F0018 だけ。
  - **回したもの**: `Check-Xlsx` 見本 21 冊（全部一致・修復なし）、e2e（`-Build`、ALL PASSED）。どちらも §11.312 からとばしていた。
  - **直したもの**: Excel への書き出しで `largest(価格表 where 下限 <= this.数量, 下限).単価` の列が値になる訳を「the name '下限' is not known」と言っていた（§11.257 の気づき）→「'largest(…)' picks one row, which has no plain Excel formula here」。`after(x)` の気づき（§11.260）は、かっこでくくった式で、書き方が 2 通りなのではないので、変えなかった。
  - **確かめたこと**: 全テスト 2,249 件が Release と Debug で `work.soro` の 1 件を除いて通った。MCP サーバー（`soro`）を配置し直した。ランダム編集は回していない（増分の作りは触っていない。**次は 430 から**のまま）。
  - **見つけたこと（利用者に聞く）**: 利用者の `samples/scenarios/work.soro` の変更（` ```md ` のブロック、`stripes blue`、scenario `大きな仕事`、`ほえほえデータ` の表）が、HANDOFF のコミット `5fa9b3f`（2026-12-19、前のセッション）に**誤って一緒に入っていた**。利用者の了承を得て、`ed6e9c8` でリポジトリの中身だけを `5fa9b3f` の前に戻した（`git update-index --cacheinfo` で、作業ツリーのファイルは触らずに。手元のファイルは前と同じ未コミットの変更のまま）。戻した形は `soro check` で test 1 件が通る。**コミットには `git add` でファイルを名指す**（`-a` や `.` を使わない）。その後、利用者の指示で手元の `work.soro` も戻し、未追跡の `samples/fixed/stock-2.soro`・`samples/scenarios/ほえほえデータ.csv` を消した。**これで全テストは Release・Debug とも 0 件の失敗**（「`work.soro` の 1 件を除く」はもう要らない）。

- **同じセッションの続き（利用者:「続けて」）: Windows のイベントログの自己試用（Lab の `trials/r79_20261219-self-evtx`、DESIGN §11.331）**。§11.324 の後、イベントログで試した回が無かったので、この機械の System・Application（`wevtutil epl`、5 万件）を MCP で読んだ。
  - **直したもの**: (1) **不具合**: フォルダの inspect が `.evtx` を除いた・列の違うログを `from "*.evtx"` で読むと SR221 → 一緒に読むログは列の和で書き直す（`Evtx.Together`、JSON の `together` と同じ形）。(2) SR221 が列を 400 個並べた → 違う列だけ（`ColumnsApart`）。(3) **overview が 473 列・5 万行で 72 秒** → 行ごとに 1 度なめる（3 秒、答えは同じ。列の多い表すべて）。(4) イベントログの overview: 書き手は `LogName`・`MachineName`、種類は `ProviderName, Id`、Warn 以上の種類も。(5) 下書きに「`TimeCreated` は UTC、`zone +09:00`」の 1 行。(6) イベント ID ほかを桁区切りなしに（`Column.Codes`、`Evtx.IsCode`）。
  - **確かめたこと**: `EvtxTests` に 3 件。全テスト 2,252 件が Release・Debug で通った（`work.soro` を戻した後に該当の組も）。CLI と `soro-dev` で実物のログ。**見ていないもの**: ランダム編集（増分の作りは触っていない。**次は 430 から**のまま）、e2e・`Check-Xlsx`（この続きの後は回していない。Excel では `Codes` の列に書式 `0` が付くはず: 確かめていない）、`ScalingProbeTests`（overview は測りの組に無い）。
  - Lab の `trials/r79_…/` と `trials/README.md` の行は置いた（Lab の commit はしていない）。
  - **静かな窓で測った（利用者:「今静かだ」）**: `shape` の `ShortHexes` の費用は見えない（`Soro.Bench` 100 万行、外した版と交互に）。`ScalingProbeTests` の全体を 6.4 万・25.6 万行で: 打ち切り 0、比は 6.3 倍以下（行 × 行は無い）。数字は DESIGN §11.331 の終わり。**`Soro.Bench` の組み立ての名前は `soro-bench.dll`**（`-o` で別のフォルダに組み立て、版ごとに比べた）。
  - **同じ窓で見つけて直した（DESIGN §11.332）**: イベントログの本の Excel への書き出しが 105 秒 → 4.9 秒（`ExcelFormula.HoldsAll`、ブックは 1 バイトも同じ）。`Check-Xlsx` 見本 25 冊は全部一致（Excel で `Id` の書式 `0` も見た）。
  - **次の候補**: 新しい試用（r80）。ほかにも「列ごとに全部の行をなめる」所が残っていないか（§11.331・§11.332 で 2 つ。`grep` で `for (int r = 0; r < t.RowCount` を列の輪の中に探す）。イベントログで、`EventLog` 6013 の文から書いた機械のゾーンを勧めるか（§11.331 の 5 で見送り: 訳は DESIGN）。

- **2026-12-19、その次のセッション: 開発のセッション自身がもう一度 nvtopps を読み、改善を計画した（Lab の `trials/r80_20261219-self`）。コードは変えていない**。利用者:「以前の .soro ファイルは見ないで進めて。この結果に基づいて、Soro の改善を計画して」。始めに見たこと: 作業ツリーはきれい、CI の最後の走りは macOS のランナーだけ（前と同じ）。配置済みの `soro`（`9f72f1c`）で、下書きは一字も直さずに通り、断り 0、ページの `{{ check }}` 2 つ ✓、所見 0。結論は r78 と独立に同じ（12-14 の 3 回の起動と db の GPU エラー・ドライバ 617.24、Pmumon の Error が更新の後に 0、9-11 のサスペンド後に止まらなかった 1 回）。つまずきは Lab の `feedback.md`。
  - **計画（この順で。どれも文法は変えない）**:
    1. **文の誤り**: `TextReport.SomeColumns` の「… and N more of its files」→「of its columns」。
    2. **SR275 を広げる（黙って成り立つ check）**: いまの `Workbook.Eval.cs` の `Vacuous` は `after`／`before` の後ろが**印の名前**で、その印が同じ表・同じ条件の `last`／`first` の形だけを見る。r80 で ✓ のまま通った 2 つの形も同じに: (a) `before first(稼働 where GPUエラー > 0)` とその場に書いた形、(b) 条件の中で表の時刻の列を同じ形の行の時刻と比べる形（`開始 < first(稼働 where GPUエラー > 0).開始`、印の `.開始` も）。`<`・`<=` は `first`、`>`・`>=` は `last` の鏡。答えが変わる本: その形の check が ✓ から –。テストは r80 の 3 形（印・その場・比べ）。
    3. **問いの `show X = next(…)`／`prev(…)` が `where` の下で黙って空になる**: 見せる式が窓を読み、並べた全部の行で空で、表に `where` が残したより多くの行があるとき、答えに 1 文（「`next(開始)` goes along the N rows `where` keeps: of all the rows of '稼働', a column `col 次 = next(開始)`」）。ページの `{{ }}` の引用でも同じ文を所見に（新しいコードか SR257 の仲間か、作るときに決める）。意味（`where` の行の上で数える）は変えない: `median(next(時刻) - 時刻) where 心拍` がそれに頼る。
    4. **`TABLE at "FILE:LINE" context N`**: いまは §11.159 の「その行（節）の中の前後」で、1 行の行では自分しか出ないのに見出しは「lines 553 to 559」。**勧め: ファイルの前後 N 行（行の境を越える、grep の `-C`）にし、尋ねた行の行に印**。節の中の行（`lines "^!!!"` の表の `at`）の使い方もそのまま満たす。`mask` の断りは今と同じファイルで効く。文の上限（`MostChosenLines`）も今のまま。手引きの `context` の 2 か所を直す。
  - **見て変えないもの**（訳は feedback.md の 6）: 下書きの `zone`、db のコードの桁区切り（どちらも §11.329 の 7・8 のまま）、セル（`0:07:54.462`）と文（`1min 27s`）の長さの見せ方、関数名が書き手の overview。
  - **確かめ方**: 全テストを Release と Debug で。増分の作りは触らない予定なのでランダム編集は要らない（**次は 430 から**のまま）。直した後に MCP サーバーを配置し直し、新しい試用（r81）で 2・3 が当たるか。
  - **続けて（同じセッション、利用者:「続けて」）: 計画の 1〜4 を全部入れた（DESIGN §11.333）**。2 は `Vacuous` が印・その場の `first`/`last`・時刻の `<`/`>` の比べ（左右どちらでも）を読む。3 は所見 **SR295**（情報、ページの引用）と問いの答えの 1 文（`RowsOf` の `out windows`、`EmptyWindows`）。4 の `context` はファイルの前後 N 行、その行の行に `*`（`ThirtyThirdTimeTests` の期待値を直した）。手引き `write:logs` 3.2 と `tasks` の 1 行、CHANGELOG の 0.4.0（拡張の CHANGELOG は生成物で .gitignore）。`EightiethTimeTests` 3 件。全テスト 2,249 件が Release と Debug で通った。CLI で r80 の本の写しに当て、`context 3` が 553〜559 を `*` つきで、`next` の 1 文が出ることを見た。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと見える。**見ていないもの**: ランダム編集（増分の作りは触っていない: **次は 430 から**のまま）、e2e・`Check-Xlsx`（拡張と書き出しの式は触っていない）。
  - **次の候補**: 新しい試用（r81）で SR275 の新しい 2 形と SR295 が当たるか。 → r81 では当たる形が書かれなかった（下）

- **2026-12-19、その次のセッション: 81 回目の試用（Lab の `trials/r81_20261219`、nvtopps のログと SQLite）。DESIGN §11.334**。始めに見たこと: 作業ツリーはきれい、CI の最後の走りは macOS のランナーだけ（前と同じ）。利用者（31 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r81 は断り 1（`md "…"`）、ページの `{{ check }}` 5 つ ✓、所見 0。
  - **入れたもの**: (1) **`end 終了 = next`**（`end next` を置き換え。終わりはどれも名前を持つ。`終了` は同じ `by` で後の時刻に始まった最初の行: 時刻・`終了.at`・`終了.COLUMN`、最後は空。行の時は `[開始, 終了)`）。作りは `TableDecl.PairEndsAtNext`、`Workbook.BegunNext`、`ended(列, "対")`。`TableDecl.NoEnd` は消した。(2) SR270 が「5 日あいて」「3 日おき」を言う。(3) ピボットの `rows` の空のキーを、問いの答えとページの表で `(empty)`（`TextReport.KeyShown`。セルそのものは空のまま）。手引き: `tasks` の本の例の頭に `md`、`across 名前 = 式` の 1 文、重なる対の `first`/`last(… at …)` の 1 文、`write` の pair の表。
  - **しなかったもの**（訳は DESIGN）: `md "…"`（6 回目。ただし手引きの例の欠けを埋めた）、真偽の列の `hide`（15 回目。所見の勧めを表の `hide` 行へ寄せるのも試してやめた: 手引きが「列ごとに下へ」と決めている）、`in "d日h時間"`、漢数字の SR268、overview の起動ごとの行数のずれ。
  - **読めなくなる本**: `end next` を書いた本（名前の無い終わりの断りが `end 終了 = next` を言う）。
  - **確かめたこと**: `EightyFirstTimeTests` 4 件、補完のテスト 1 件の期待値。全テスト（Release）は補完の 1 件の期待値を直す前に 2,252 件が通り、直した後にその組を回した。Debug は下に。r81 の本の写しを `end 終了 = next` に書き直し、CLI で旧エラー 80 件が合うこと、`終了 - 開始` を見た。Debug（名前の見張りつき）は全 2,253 件が通った。ランダム編集 430〜435（Release、78 件 × 6 回 × 24 手、合成の本に `end 終了 = next` の対がある）は全部一致。**次は 436 から**。**見ていないもの**: e2e（補完の候補の形が変わった）、VSIX、`Check-Xlsx`（書き出しの式は触っていない）。
  - **コミットは `e3cf931`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `end 終了 = next` と新しい手引きが見える。Lab の `trials/README.md` に r81 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r82）で、本の頭の `md` が字下げで書かれるか（手引きの例を足した後の最初の回）、`end 終了 = next` の `終了` が使われるか。e2e。

- **同じセッションの続き: 見せない列は自分の行で `hidden col`（DESIGN §11.335）**。利用者:「これまでに繰り返し提案されて却下してきた提案は？」→ 一覧（`flag` 15 回がいちばん多い）→「flag の件を、一貫した文法になる形で導入する方法を考えて」→ 案（初めは宣言の語に `hide`）→「hide というキーワードは適切なの？」→ `hidden col` に直して「hidden col で実装して」。
  - **決まり**: 自分の行を持つ列は `col` か `hidden col` で見せ方が決まる。`hide A, B` は自分の行を持たない列（ファイル・対・ピボットの列）だけ。自分の行を持つ列を名前で `hide` すると SR110、表の `show` に `hidden col` の列を並べても SR110。パターンの `hide 予*` は断らない（訳は DESIGN）。
  - **変えた所**: `ColDecl.Hidden`、`BookParser.Child`（`hidden col` を `col` として読み `TableDecl.Hide` に名前を足す）、`Workbook.Build` の show/hide の輪の頭の 2 つの断り、`GridEditor.Hide`・`Unhide`・`OwnLine`、`PivotEditor` の正規表現、所見 SR283・SR294・SR285・SR278 の勧め、補完（語の一覧、`hidden col NAME ` の後、`hide ` の後は自分の行を持たない列だけ）、色付け、手引き（`write` の表の表・`tasks` の「条件は列」）、FEATURES、CHANGELOG。
  - **手引き `write` は上限の際**（64,234 字で落ち、表の表の 5 行を縮めて 64,000 字に収めた）。
  - **確かめたこと**: 全テスト（Release）2,254 件が通った（直す前に 15 件が落ち、`col` ＋ `hide` の組のテストと文面・行番号の期待値を直した。`SeventyFourthTimeTests.A_pivot_of_many_empty_cells…` は全体の負荷の下で 1 度 20.4 秒で落ち、単独で 1 秒、次の全体では通った）。r81 の本の写しを `hidden col` に書き直して CLI で同じ答え（check 5 つ ✓）、古い本は SR110 が書き方を言う。Debug（名前の見張りつき）も全 2,254 件が通った。e2e（`npm run build` の後 `-Build`）は ALL PASSED。ランダム編集 436〜441（Release、78 件 × 6 回 × 24 手。合成の本の編集の `hide {c}` は自分の行を持つ列に当たると SR110）は全部一致。**次は 442 から**。**見ていないもの**: VS Code の画面での色付けと補完（VSIX の作り直しが要る）、プレビューで列を隠す・見せる操作を画面で（単体テストで見た）。
  - **この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `hidden col` と新しい手引きが見える。
  - **次の候補**: 新しい試用（r82）で `hidden col` が手引きどおりに書かれるか（SR283 の勧めの 1 行がそのまま写されるか）、古い組を書いたときの SR110 が 1 往復で直るか。 → r82 で手引きどおりに書かれた（下）

- **2026-12-19、その次のセッション: 82 回目の試用（Lab の `trials/r82_20261219`、OneDrive の setup ログ）。DESIGN §11.336**。始めに見たこと: 作業ツリーはきれい、未 push は `d00523b` まで、CI の最後の走りは macOS のランナーだけ（前と同じ）。利用者（32 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r82 は `hidden col` を手引きどおりに書いた。不満は読む前の段に集まった。ログの実物は無いので、同じ形の合成のフォルダ（BOM の無い UTF-16LE、1 回の実行で 1 ファイル）で試してから決めた。
  - **入れたもの**: (1) **不具合: BOM の無い UTF-16 のログが inspect で「no text (a binary file)」**（読み手の判定は読めていた。`Inspector.Binary` が BOM だけを見ていた）。フォルダの「Not read」は拡張子ごと。(2) 下書きの format が、すべての行が `名前: ` で始まるとき `{発信}: {内容}`（`PatternRows.Colon`）。(3) **overview が「ファイルの間」を沈黙と別に言う**（あるファイルの最後の行から別のファイルの最初の行までの、誰も書かなかった時。書き手の沈黙のうちそれで覆われるものは数えない）、沈黙の pair の案に「`by` なしは誰も書かなかった時」「ファイルの列を `by` に」。(4) **`filename "{種類}_{日:date}_{_}_{pid:int}.log"`**（`find` と同じく `col 名前 = 型(match(file(), …))` を作る。名前がそう書かれていないファイルは **SR296**）。(5) SR268 に `本・人・名・枚・通・度`。(6) **不具合: データベースの表だけのフォルダの答えが下書きを付けなかった**。手引き: `write` の 3.1 に `filename`（上限の際: `series()` の例と Excel の 1 文を縮めて 64,000 字以下）、`tasks` の表に 1 行。補完・色付けに `filename`。
  - **しなかったもの**（訳は DESIGN）: `all(T … by K, 条件)`・`after 印` の `by`（`by` が 2 つの意味になる）、`spans` の丸め（規則は 1 つ。`text()` は書式どおり）、mark と列が同じ条件の所見。
  - **答えが変わる本**: 無い（overview の文と inspect の下書きだけ。`filename` は新しい行）。
  - **確かめたこと**: `EightySecondTimeTests` 9 件、`FortiethTimeTests` の pair の案は 1 文の位置を後ろへ（pair の塊はそのまま写せる）、`LspTests` の補完の順に `filename`。全テスト 2,263 件が Release と Debug で通った。e2e（`npm run build` の後 `-Build`）は ALL PASSED。合成のフォルダで CLI（inspect・overview・`filename`・SR296）。**見ていないもの**: 実物の OneDrive のログ（この機械に無い）、ランダム編集（増分の作りは触っていない: **次は 442 から**のまま）、VSIX の色付けを画面で、`Check-Xlsx`（`filename` の列は `match(file(), …)`: Excel へは値のはず、確かめていない）。
  - **コミットは `3078de7`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `filename` と新しい手引きが見える。Lab の `trials/README.md` に r82 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r83）で `filename` が書かれるか（手引きの `tasks` の表の 1 行から）、実物のファイルごとの実行のログ（setup 系、インストーラー）で「Between files」の段が推測を誤らせないか。 → r83 で書かれた（下）

- **2026-12-19、その次のセッション: 83 回目の試用（Lab の `trials/r83_20261219`、OneDrive の setup ログの実物）。DESIGN §11.337。足した語は無い**。始めに見たこと: 作業ツリーはきれい、CI の最後の走りは macOS のランナーだけ（前と同じ）。利用者（33 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r83 は断り 0、下書きは一字も直さずに通り、`filename` を書いた。**今回はこの機械に実物のログがある**（`%LOCALAPPDATA%\Microsoft\OneDrive\setup\logs`、r83 の本は `~\SoroAnalyses\onedrive-setup-2026-12-19\`）。
  - **入れたもの**: (1) 行のログの `level "!ERROR!" Error, "!WARNING!" Warn` は**前から書けた**（手引きが節だけと書いていた）: 手引き 2 か所と、inspect の下書きが行の中の `!ERROR!` の類を見つけてこの行を書く（フォルダは種類の全ファイルで）。(2) **集計の中の窓が SR212 で断られていた**: `max(runs(logs.時刻 gap 1s) where 失敗)`・`max(cumsum(logs.x) where …)`（`QualifiedTable` が窓の中を見ていなかった）。`countRuns` は作らない。(3) `logs.file()`・`logs.line()` ほか（`CallExpr.OfTable`）: 余白の集計で行の場所（ピボットの `countDistinct(file())` と同じ形）。補完も（集計の括弧の中だけ）。(4) `around` の重なる窓を 1 つの塊に（問い・`marked within`・ページの引用）。(5) `has any` の大小だけ違う語は 1 語。(6) 問いで時刻を手で挟んだら `during A to B` の 1 行。
  - **しなかったもの**: check の下の `value`（値の置き場が 2 通りになる。余白の `value` を check のすぐ上に置けばよい）。
  - **答えが変わる本**: 無い。
  - **コミットは `a86eb74`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい下書き・手引き・`logs.file()` が見える。Lab の `trials/README.md` に r83 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r84）で、下書きの `level` の行がそのまま使われるか、`max(runs(…) where …)`・`logs.file()` が手引きから書かれるか。e2e（補完の候補が増えた）。
  - **確かめたこと（r83）**: `EightyThirdTimeTests` 5 件、補完のテスト 2 件は集計の外で `file()` を出さないことで元のまま通る。手引き `write` は上限の際（3.1 の文を詰めて 64,000 字未満）。全テスト 2,268 件が Release と Debug で通った。r83 の本の写しで CLI（実物のログ）。**見ていないもの**: ランダム編集（増分の作りは触っていない: 集計の表を探す所と問いの文だけ。**次は 442 から**のまま）、e2e・VSIX（補完の候補が増えた）、`Check-Xlsx`（`logs.file()` の集計は Excel へは値のはず: 確かめていない）。

- **2026-12-19、その次のセッション: 84 回目の試用（Lab の `trials/r84_20261219`、OneDrive の setup ログの実物）。DESIGN §11.338。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI の最後の走りは macOS のランナーだけ（前と同じ）。利用者（34 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r84 は断り 0、問い 11 回で結論。いちばん重い指摘は **`count(重さ = "Error")` が黙って全行を数えた**（769、正しくは 45）。
  - **入れたもの**: (1) **`count(条件)` と `count(真偽の列)` を SR216 で断り、`count(where …)` を言う**（`Workbook.Names.cs` の `TruthCountedWrong`・`Truth`。見回りの `AggregateWrong` と評価器の `Aggregate`・`OverRows`・`AggregateOver` が呼ぶ）。(2) SR270 が「約・およそ・ほぼ ＋ N 日」を拾う。(3) フォルダの inspect が、下書きに入れたデータベースの表の列名を言う。手引き: `write` に `count(版 = 対象)` でない 1 句と、SR268 の文字の数に「読まなかったファイルの数でない」、`tasks` の表に 2 行（行に引き継ぐ値 `版 ?? last(版 before this.時刻 by 元)`、ファイルごとの「次」のピボット）。
  - **しなかったもの**（訳は DESIGN）: `files(…)`（2 回目）、`held(…)`（今の文法で書ける）、印と `by` の所見、`sort count()`、SR283 を 3 回目から、`=` 2 つ。
  - **答えが変わる本**: `count(条件)`・`count(真偽の列)` を書いた本（SR216）。
  - **コミットは `0487dde`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと AI に新しい断り・下書き・手引きが見える。Lab の `trials/README.md` に r84 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r85）で、`count(where …)` が手引きどおりに書かれるか、`tasks` の 2 行（引き継ぐ値、ファイルごとの「次」）が使われるか。e2e。
  - **確かめたこと**: `EightyFourthTimeTests` 3 件、`EightySecondTimeTests` の下書きの文。全テスト（Release）2,271 件は 2 件を除き通り、その 2 件（手引き `write` の上限 64,000 字: 縮めて通した、`SeventyFourthTimeTests` の時間: 全体の負荷の下で 20 秒、単独で通る。前の回にも出た）は単独で通った。Debug（名前の見張りつき）は全 2,271 件が通った。`soro check "samples/**/*.soro"` に SR216 は無い（外れる 2 冊は前からの見せるための check）。r84 の本の写しと実物のログで CLI。**CLI の注意**: `Soro.Cli\bin\Release\net10.0\soro.exe` は古い単一ファイルの版のことがある（21:39 のまま、`dotnet build` で作り直されない）: 確かめるときは `dotnet Soro.Cli\bin\Release\net10.0\soro.dll`。**見ていないもの**: ランダム編集（増分の作りは触っていない: 断りを返すだけ。**次は 442 から**のまま）、e2e・VSIX、`Check-Xlsx`（書き出しの式は触っていない）。

- **2026-12-19、その次のセッション: 85 回目の試用（Lab の `trials/r85_20261219`、OneDrive の setup ログの実物）。DESIGN §11.339。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、未 push は 60、CI の最後の走りは macOS のランナーだけ（前と同じ）。利用者（35 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r85 は断り 0、`count(logs where …)` を手引きどおりに書いた（§11.338 の断りは出ていない）。
  - **入れたもの**: (1) **SR282 が `countDistinct(X where L) = countDistinct(X where R)` を言う**（数が同じでも同じものでない。r85 の check は 15 = 15 で ✓ だった）。案は R が X ごとに決まるかを実際に数えて出し分ける: 決まるなら `countDistinct(X where R and L) = countDistinct(X where R)`、決まらないならピボットと `all(…)`。**片側の形だけを言う初めの案は、行ごとの条件では 0 になり誤り**（テストで気づいた）。(2) sort の式が show の式と同じなら名前を言う。(3) `: hex`・`: word`・`: level` の SR218 が `hex(コード)` を言う。(4) **手引きの誤り**: 「空のセルの行は where に選ばれない」は大小だけ。`!=`・`not has`・`not in` は空の行を選ぶ（実物で `試行結果 != "0x00000000"` は 15,194 行）。`write` 3.8 と `tasks` の段を直した。意味は変えていない（訳は DESIGN）。(5) overview が束で書く書き手に「bursts 1d apart」を添える（沈黙の数え方は変えていない: 実物で束の間が 1 分〜1 日の二山だった）。手引き `tasks` の表に「ある種類のどのファイルにもこの行がある」の 1 行。
  - **しなかったもの**（訳は DESIGN）: `sort count()` を式で読む（3 回目）、`all(… by 元, …)`、`by 元 of 印`、列の行の `mark`、`is not empty` が要らないという所見、`hex` の型、束の間の何倍かを沈黙の境に。
  - **答えが変わる本**: 無い。
  - **確かめたこと**: `EightyFifthTimeTests` 5 件。全テスト（Release）2,276 件は手引き `write` の上限の 1 件（64,212 字: 空のセルの段を詰めて 64,000 字未満、単独で通った）を除き通った。Debug（名前の見張りつき）は全 2,276 件が通った。`soro check "samples/**/*.soro"` に SR282・SR218 は無い（よく終わらない 2 冊は前からのもの）。r85 の本の写しと実物のログで CLI。**見ていないもの**: ランダム編集（増分の作りは触っていない: SR282 の確かめは check が読む列だけを読む。**次は 442 から**のまま）、e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。
  - **コミットは `c8a7520`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい所見・断り・手引きが見える。Lab の `trials/README.md` に r85 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r86）で、SR282 の案がそのまま写されるか、`!=` に `is not empty` が手引きから書かれるか。手引き `write` は上限の際のまま。

- **2026-12-19〜20、その次のセッション: 86 回目の試用（Lab の `trials/r86_20261219`、OneDrive の setup ログの実物）。DESIGN §11.340。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI の最後の走りは macOS のランナーだけ（前と同じ）。利用者（36 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r86 は約 20 回の呼び出しで結論、ページの check 5 つ ✓。
  - **入れたもの**: (1) **対の端と行を `=`・`!=` で比べると「同じ行か」**（`first(沈黙 where 後 = 失敗)` はその行が終わらせた沈黙。前は「cannot compare a date and time with a row」。`Workbook.RowOfEnd`・`ItsRow`、`Operate`）。Excel へは値で（前は時刻と場所を比べる式で 0 になった: `ExcelFormula.RowAgainstTime`）。(2) 無い列の断りが、その表から作る対・ピボットの名前を言う（`失敗.前` → 対 `沈黙` の端、`first(沈黙 where 後 = ROW)`。`Workbook.MadeOf`）。(3) **問いの `by` の無い `prev`・`next` が、複数のファイルの表でファイルを越える所を 1 行で言う**（`Workbook.AcrossFiles`。実物で 360 か所）。(4) SR268 が `5 回目` などの n 回目を拾う（`行目` は拾わない、`2 つ` は前の決めのまま）。(5) フォルダの inspect が、下書きに入れたデータベースの表の行の数を言う。手引き `tasks`: 同じファイルの直前の行、`count(… where changed(版))`、`before 印 within 1min`、「The silence a row ends」。
  - **しなかったもの**（訳は DESIGN）: 窓を複数ファイルの表で既定でファイルごとに（意味が `from` の形で黙って変わる、回したログで誤り）、本の所見にすること、`level` での取り出し（`find(内容, "! ({コード})")` で書ける）、`ending`・`starting`、`changes(…)`、`2 つ`、下書きから表を外すこと。
  - **答えが変わる本**: 無い（`後 = 行` は前は誤り）。SR268 は n 回目を書いたページに新しく出る（情報）。
  - **確かめたこと**: `EightySixthTimeTests` 4 件、`ThirtyFifthTimeTests`・`EightySecondTimeTests` の期待値。全テスト 2,280 件が Release（Excel の直しの後にもう一度）と Debug（その直しの前の版。直しの後は r86 と書き出しのテスト 30 件）で通った。
  - **コミットは `41e4d4f`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい比べ・断り・問いの注・手引きが見える。Lab の `trials/README.md` に r86 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r87）で、`where 後 = 行` が手引きの沈黙の段から書かれるか、問いの注を見て `by 元` が足されるか。

- **2026-12-20、同じセッションの続き: `sort` は式を取る（DESIGN §11.341）**。利用者:「繰り返し提案されて断ったものには何があるの？」→ 一覧 →「上手に導入できるものはないだろうか」→ `sort` に式（`by` と同じ形）を勧め →「良い」。
  - **決まり**: 表・ピボット・対の `sort` の行、群の問い、行の問いの `sort` は式を取る（`sort count() desc`、`sort 最後 - 最初 desc`、`sort len(内容) desc`）。名前はその列の式。本の側は式を見せない列 `sort: 式`（`BookParser.SortedBy`）にして名前で並べる（同じ式の列があればそれ）。並べ替えの作りは触っていない。
  - **残した継ぎ目**: 集計の中の `sort`（`first(… sort 列)`、`cumsum(x sort 月)`、`rank`、`largest(…, 列)`）は列の名前のまま。式は「列にしてから」と断る。窓の覚え書きが列に結びついているため（作るならランダム編集の深い回と一緒に）。
  - **確かめたこと**: `SortByFormulaTests` 4 件、前の断りを期待していた 3 件（`EightyFifthTimeTests`・`GrammarReviewTests`・手引きの上限: `write` を 64,000 字未満に詰めた）。全テスト 2,284 件が Release と Debug で通った。**見ていないもの**: ランダム編集（合成の本に式の `sort` は無い。増分の作りは触っていない: **次は 442 から**のまま）、e2e・VSIX（色付けで `sort` の後ろの式がどう見えるか）、`Check-Xlsx`（見せない列は値か式か確かめていない）。MCP サーバーは配置し直した。
  - **次の候補**: ~~集計の中の `sort` に式~~（下で入れた）、`md "…"` の 1 行を言語全体の決まりにできるか。

- **2026-12-20、同じセッションの続き: 集計の中の `sort` と `largest`・`smallest` の列も式を取る（DESIGN §11.342）**。利用者:「集計の中の sort にも式を広げるべき？」→ 勧め →「進めて」。これで `sort` はどこでも式を取る。
  - **作り**: 窓の作りと増分の記録は触っていない。`ExprParser.SortedBy` が式を `sort: 式` の名前にし、`BookParser.SortColumns`（`Finish` の頭）が、集計がたどる表にその見えない列を作る（集計が名指す表、無ければ式の立つ表。ピボットの列の中では集計は元の表、窓はピボット）。問いは `Workbook.SortedAsked` が列を足した版の本（`BookParser.Also`）で答える。式は算術の段まで、`this.` と集計は断る。
  - **触るときの注意**: 本の中で式を持つ所を足したら（新しい種類の行）、`SortColumns` の見回りにも足す（漏れるとその式の `sort` は「no column 'sort: …'」になる）。中だけの列は `GridEditor.Sorting`・`TableData.Sayable` で人と AI に見せない。
  - **確かめたこと**: `SortByFormulaTests` 6 件（別の表を並べる式の足し引き 5 版で、増分の本と開き直した本が同じ）、全テスト 2,286 件が Release と Debug で通った。`Check-Xlsx` は試しの本 2 冊の 875 個が一致。**ランダム編集 442〜447（78 件 × 6 回 × 24 手、23 分）と、手順を記録した 448〜459（orders・join・合成の本、12 回 × 24 手、18 分）は全部一致**。合成の本に式の書き換えを 3 通り足した（記録で 4 通りとも出たことを見た）。**次は 460 から**。
  - **見ていないもの**: e2e・VSIX（補完と色付けで `sort` の後ろの式）、問いが列を足した版の本を作る速さ（大きなログで 1 回、本を前の版から作り直す）。
  - **一括置換で `ExcelFormula.cs` を 1 度壊して git から戻した**（`@(@(a, b))` が平らになる、記憶にある落とし穴の 3 度目）。

- **2026-12-20、その次のセッション: 87・88 回目の試用（Lab の `trials/r87_20261220`・`trials/r88_20261220`、OneDrive の setup ログの実物）。DESIGN §11.343。足した語は `{{ check 名前 label }}` の `label` だけ**。始めに見たこと: 作業ツリーはきれい、CI は `a9d59ce` の走りが途中（その前の `4181ef8` は緑）。利用者（37 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r87 の途中で r88 が届き、合わせて吟味した。
  - **入れたもの**: (1) **`min(at)`・`max(at)` を SR216 で断り `first(at)`・`last(at)` を言う**（場所は文字で、実物で `max(at)` が `:99`、本当の最後は `:822`。`Workbook.Names.cs` の `PlaceOrderedWrong`）。(2) **SR297**: ピボットの `rows 日 = 時刻.date` が元の表の別の列 `日` と同じ名前（集計の中と外で `日` が別のもの。その列を読む式 `rows 内容 = firstLine(内容)` は前からの決まりで出さない。`Workbook.RowsNamed.cs`）。(3) **`{{ check 名前 label }}`** はラベルと印（r87・r88 が続けて「…。✓。」）。(4) 問いの `where … context` の断りが書き方を言う。(5) **inspect**: パターンの答えが `level` の印の有無で種類を分けていた（フォルダは 1 種類、パターンは 3 種類と言った）→ 分けず、`level` は全ファイルから。**下書きに `filename`**（名前の形が全ファイルで揃い、日付か数を言うとき。`{種類}_{開始:datetime yyyy-MM-dd_HHmmss}_{番号:int}-{番号2:int}.log`。`Inspector.FileNameShape`）。(6) SR268 の文がまとまりの数 `max(runs(T.時刻 gap usual) where …)`、読まなかったファイルの数は数なしで、ログの 1 行の数は value、を言う。手引き `tasks` の表に 2 行（まとまりの数、群の最初の場所）と 3 句（`level` の後ろのコード `find(内容, "! ({コード})")`、`filename` の日時、`label`）、`write` に `label`（上限の際: 1 文を詰めた）。
  - **しなかったもの**（訳は DESIGN）: `cond`／`mark col`（16・17 回目）、`files(…)`（3 回目）、`level` での取り出し（2・3 回目）、`!=` の意味、`by 元 of 印`。
  - **答えが変わる本**: `min(at)`・`max(at)` を書いた本（SR216）。SR297 は警告で新しく出る。
  - **確かめたこと**: `EightySeventhTimeTests` 6 件。r87 の本の写しと実物のログで CLI。`soro check "samples/**/*.soro"` に SR216・SR297 は無い（外れる 2 冊は前からのもの）。全テスト 2,292 件が Release と Debug で通った。**続けて確かめた（同じセッション、利用者:「残りの確かめをやって」）**: `{{ check 名前 ` の後ろの補完に `label`・`show`（本の check の名前のときだけ。`CompletionAuditTests` に 2 行）。色付けは要らない（ページの中は文法が塗らない決まり）。`npm run build`・`npm run unit`（16 件）、e2e（`-Build`）は ALL PASSED。`Check-Xlsx` は見本 25 冊・14,777 個が一致・修復なし、r87 の本の写し（`first(at)` は値で書く）も一致。**ランダム編集 460〜465（78 件 × 6 回 × 24 手）は全部一致**（44 分。いつもの倍: 待ちのループが横で回っていた。**次は 466 から**）。VSIX は `tools/Package-And-Install.ps1 -NoInstall` で作った（入れるのは利用者）。**見ていないもの**: VS Code の画面で補完の窓。
  - **コミットは `7763968`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい断り・所見・下書き・手引きが見える。Lab の `trials/README.md` に r87・r88 の行を足した（Lab の commit はしていない）。
  - **続けて: `note "…"`・`book "…"`（DESIGN §11.344）**。利用者:「フェンスなしで md を書けるようにしたのは、正しい判断だったかな」→「2（浅すぎた文章の行が `note …` として黙って読まれる）の妥当な直し方は？」→「直して」。言葉を取る語（`book`・`note`・`title`・`xlabel`・`ylabel`）はどれも引用符の文字（`BookParser.Said`）。引用符なしは SR110。本を書く所（inspect の下書き、`soro new`、`PivotAdvisor`、CLI、報告、拡張の「新しい本」）は `Lexer.Literal`、補完は `note "$1"`、色付けは語だけ。**読めなくなる本**: 引用符なしの `note`・`book` の本すべて（見本 23 冊・テスト 17 ファイル・e2e・文書は書き換えた。Soro-Lab の `kits/` は Lab のセッションの仕事）。全テスト 2,299 件（Release・Debug）、e2e ALL PASSED。
  - **次の候補**: 新しい試用（r89）で、下書きの `filename` がそのまま使われるか、`label` と `max(runs(…))` が手引きから書かれるか。r86 の本の写しと実物のログで CLI（問いの注、`count(沈黙 where 後 = 行)`、断り、Excel の注）。**見ていないもの**: ランダム編集（増分の作りは触っていない: 比べの頭で端を読み直すだけ。**次は 442 から**のまま）、e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（Excel へは値に変えただけ）。

- **2026-12-20、その次のセッション: 89 回目の試用（Lab の `trials/r89_20261220`、OneDrive の setup ログの実物）。DESIGN §11.345。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、未 push は `7763968` からの 4、CI の最後の走り（`a9d59ce`）は緑。利用者（38 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r89 は断り 0（ページの SR257 が 2 件）、問い 11、下書きは名前を変えただけで通った（`filename` と `level` の行はそのまま使われた）。
  - **入れたもの**: (1) ページの `{{ check 名前 "ラベル" 式 }}` が SR257 で余白の 1 行と `{{ check 名前 label }}` を言う（同じ名前の check があれば名前で引けと）。(2) 群の問いの `show 時刻 … by 型` は、どのセルも「unknown name」だったのを 1 文で断り `first(時刻)`・`first(at)` を言う（`Grouped`）。(3) **ピボットの `col 場所 = at` が黙って空だった** → SR208 で `first(at)`。(4) **`and`・`or` の空の側が左右で違った**（左なら右が何でも SR303）→ ほかの誤りと同じに、もう一方が決められればその答え、決められなければ SR303 で `X ?? false` を言う。手引き `tasks`: `find` の `{結果:hex}`・`{件数:int}`、書き手ごとの復旧を行の集まりの印で（`table 試行` ＋ `mark 復旧 = 試行 where 成功 and (prev(失敗 by 元) ?? false)`）、`countDistinct(… where R and L) = countDistinct(… where R)` が全称であることの 1 句。
  - **一度入れて戻したもの**: 空の真偽を「言えない」（SR301）にし、`where` そのものが空なら行を選ばない形。前からの決まり `EmptyOfOthers`（「それが偽かは本が言う」）のテストとぶつかり、誤りのまま左右対称にする形に揃えた（訳は DESIGN の 4）。
  - **しなかったもの**（訳は DESIGN）: ページの中での check の定義（置き場が 2 つ）、`all(… by 元, …)`、`flag`（18 回目）、両側の `by` の印（今の文法で書ける）、`around` の既定の列、2 行のデータベースの表を下書きから外すこと。
  - **答えが変わる本**: 空の真偽を `and`・`or` の左に書き、右が決める行（誤りが真偽に）。ピボットの `at`（空が SR208 に）。
  - **確かめたこと**: `EightyNinthTimeTests` 4 件。r89 の本の写しと実物のログで CLI。全テスト 2,303 件が Debug と Release で通った（Release の `SeventyFourthTimeTests` の時間の 1 件は全体の負荷で落ち、単独で通った: 前からのもの）。**Debug で 1 度、小さなスタックの深い式のテストが落ちた**: `EvalBinary` のフレームが育った → `and`・`or` を `Logic` に分けた（`+` の長い式の道は前より小さい）。**ランダム編集 466〜471（78 件 × 6 回 × 24 手、23 分）は全部一致**（`and`・`or` の評価を変えたので回した。**次は 472 から**）。この版で MCP サーバー（`soro`）を配置し直した: `/mcp` でつなぎ直すと AI に新しい断り・手引きが見える。**見ていないもの**: e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。
  - Lab の `trials/README.md` に r89 の行を足した（Lab の commit はしていない）。

- **2026-12-20、その次のセッション: 90 回目の試用（Lab の `trials/r90_20261220`、OneDrive の setup ログの実物）。DESIGN §11.346。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI の最後の走り（`418af48`）は緑。利用者（39 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r90 は断り 0、問い 23、ページの `{{ check }}` 4 つ ✓。
  - **入れたもの**: (1) **集計の外の `prev`・`next`（行の問いの列、群の問いの鍵）が自分の `where` を持たず、問いの `where` が表を狭めていれば、答えがいつも 1 文で言う**（残した行に沿うこと、表全体なら `col`、残した行だと明示するなら `prev(… where 条件 …)`）。窓に `where` を書けば黙る。ページの SR295 も同じ判定（前は「見せた行の全部で空」のときだけ）。**意味は変えなかった**: r90 の (a)（問いの行の窓だけ表全体に）は、ピボットの `where` と `table … where`（§11.112 の `runs` の意図）と割れる。(2) overview の「Nobody wrote」はファイルの間を除き「within a file (…, besides the 19 between files above)」。(3) `around` で切られた時点は、時点の行から並べ、前の行は `before`:`after` の比で（1 つの時点も）。手引き `tasks`: `find` の `{名前}` は列の名前、2 つは `find` 2 つ、同じ書き手の回復は `and 元 = 最後の失敗.元`、`prev(… by 元)` は `where` の下では残した行に沿う。
  - **しなかったもの**（訳は DESIGN）: `find` の `{}`・`extract`、`all(… by)`（4 度目）、`by K of ROW`、`level` の取り出し、`{{ code … }}`。
  - **答えが変わる本**: 無い（ページの所見 SR295 が増えうる: `where` の下の窓で、自分の `where` の無いもの）。
  - **確かめたこと**: `NinetiethTimeTests` 4 件、`EightiethTimeTests` の SR295 の期待値。r90 の本の写しと実物のログで CLI（check 4 つ ✓、注、overview、`around` の 8 つの時点）。全テスト 2,307 件が Release と Debug で通った。**見ていないもの**: ランダム編集（増分の作りは触っていない: 答えの文と overview と `around` の並べ方だけ。**次は 472 から**のまま）、e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。
  - **コミットは `c7b2a76`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい注と手引きが見える。Lab の `trials/README.md` に r90 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r91）で、`where` の下の `prev` の注を見て `col` か窓の `where` に書き分けるか、`around` の時点から並べた行で 1 回で足りるか。

- **2026-12-20、同じセッションの続き: 見送った提案の見直し（DESIGN §11.347）**。利用者:「見送ったもので、文法を整理して上手に導入できる可能性があるものはないの？」→ 3 つを勧め →「良い」。
  - **入れたもの**: (1) **全称は `all(T where A, any(T where B by 元))`**（`by` の今の意味のまま書けた。4 回断ってきた `all(… by)` の答え）。手引き `tasks` の表の行と SR282 の案をこの形に。(2) **`find` を整理**: 表の下の行 `find 内容 "/Win/Patch/{元版}/{先版}/"` が名前ごとに列を作る（`format`・`filename` と同じ「波括弧の名前が列」）、式の中の関数 `find(内容, "hr={:hex}")` は名前なしの `{}` を取り、`{名前}` は SR303 で行の形を言う。節の表の `find "…"` は前のまま。(3) 誰も尋ねていない所の `by` は SR212 で `and wc = 印.wc` を言う（前は「unknown name」）。
  - **読めなくなる本**: 関数の `find` に `{名前}` を書いた本すべて。Soro-Lab の `kits/` に当たるものがあれば Lab のセッションが直す。
  - **確かめたこと**: 全テスト 2,309 件が Release と Debug で通った（手引き `write` の上限の 1 件は `find` の行を詰めて単独で通した）。r90 の本の写しを新しい形にして実物のログで CLI。Lab の `kits/` に古い `find` の書き方は無かった。**コミットは `455b2f7`**（push していない）、この版で MCP サーバーを配置し直した。**見ていないもの**: ランダム編集（増分の作りは触っていない: `find` の行は `filename` と同じ読み替え。**次は 472 から**）、e2e・VSIX（補完の説明を変えた。色付けは `find` が前から語）、`Check-Xlsx`（`find` の列の書き出しは前と同じ式の形）。

- **2026-12-20、その次のセッション: 91 回目の試用（Lab の `trials/r91_20261220`、OneDrive の setup ログの実物）。DESIGN §11.348。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI の最後の走り（§11.345 の push）は緑、未 push は `c8d8547` まで。利用者（40 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r91 は §11.347 の後の版（関数の `find` を `{}` で書いた）、断り 1、問いの失敗 2、ページの check 3 つ ✓。
  - **入れたもの**: (1) **問いの `where` の下で、表を名指さず尋ねる行を言う集計**（`last(版 before this.時刻)`、`count(by 元)`）も、残した行の上を数えることを答えが 1 文で言う（表全体は `last(logs.版 before this.時刻)`、残した行と明示は `last(版 where 条件 before …)`）。意味は変えていない（§11.346 のまま）。群の鍵・ページの SR295 も。(2) **`find` の書式の終わりの `?` は文字**（`find(内容, "ODSP_Sync_Client/{}?")`、URL）。行の `format` は今までどおり断る。(3) **問いの `show`・`by` の名前が表の列と同じなら答えが言う**（SR202・SR297 の問い版）。合わせて、群の問いの「empty on every row」が表の列の式を言っていた前からの不具合を直した。(4) `soro_query` の `count(…), logs show …` が「行の問いは 1 つずつ」と言う。手引き `tasks` の「what went wrong for others」に 1 項（出来事は `changed` で数える）。`tasks:logs2` は上限 36,000 字の際（2 項を詰めた）。
  - **しなかったもの**（訳は DESIGN）: `flag`（19 回目）、`level` での取り出し（4 回目、`find` の行で書ける）、問いの窓・集計を表全体に、`{x:to "?"}`、check のラベルの `{{ }}`、後ろの `hidden`、下書きの `zone local`（ほかの機械のログで黙って違う時刻になる）、`.otc` を下書きから外すこと、`around` の既定の列。
  - **答えが変わる本**: 無い（`find` の終わりの `?` は前は誤り）。
  - **確かめたこと**: `NinetyFirstTimeTests` 4 件。r91 の本の写しと実物のログで CLI。全テスト 2,313 件が Debug で、Release でも通った（Release の手引きの上限の 1 件は詰めて単独で通した）。**見ていないもの**: ランダム編集（増分の作りは触っていない: 答えの文と `find` の書式の読み方だけ。**次は 472 から**のまま）、e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。
  - **コミットは `50985bc`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい注・断り・手引きが見える。Lab の `trials/README.md` に r91 の行を足した（Lab の commit はしていない）。
  - **次の候補**: 新しい試用（r92）で、集計の注を見て `logs.版` か自分の `where` に書き分けるか、`find` の `{}?` が URL で使われるか。

- **2026-12-20、同じセッションの続き: `subset 名前 where 条件`（DESIGN §11.349）。足した語は `subset`、消した形は条件の `hidden col` と余白の行の集まりの `mark`**。利用者:「flag が繰り返し提案されるのはなぜだろう。ガイドに記述が足りないのか、実際に文法を変えるべきなのか」→ 見立て（手引きは足りていた。条件に名前を付ける綴りが 2 つあり、いちばん多く書く行が `hidden col X = A = B` だった）と、2 つを 1 つにまとめる勧め →「設計を詰めて実装して」。
  - **決まり**: 表（ピボット・対・compare も）の下の `subset 失敗 where 条件` が、条件（`where 失敗`、`not 失敗`、ピボットの `count(where 失敗)`、`mark where 失敗`）と行の集まり（`count(失敗)`、`first(失敗).時刻`、`失敗 show …`、`{{ 失敗 }}`、表の行の中の `last(失敗).元` も）の両方。見せない、タブなし、★ なし。条件は行ごとに読み、時の言葉を終わりに取る（`around 印 within 30s` も）。`hidden col X = 条件` と余白の `mark X = T where …` は SR110 で subset を言う。群の中の `count(失敗)` は SR216（全部の行で、群ごとでない）。SR285 は消した。
  - **作り**: 見せない列（`ColDecl.Subset`）＋その表から作る表（`TableDecl.Subset`、元の `OfMark`）を 1 行から。名前の読み分けは `Workbook.Eval.cs` の `Valued`（`IsColumnHere`・`AsksRow`）。`ExprParser.Condition` が `around` を取る。群の断りは `Workbook.Names.cs` の `SubsetOfGroupsWrong`（評価の入口 `Eval` の 495 行と名前の前読みの 2 か所）。
  - **残した継ぎ目**: subset の `around` の時点は 1 つの行か時刻。行の集まりを時点に（`around 落ち within 1s`）は表の `where` で（タブができる）。
  - **読めなくなる本**: 条件の `hidden col` を書いた本すべて（r83〜r91 の本も）、余白の `mark X = T where …`。見本に当たるものは無かった。テスト 22 ファイルを書き換え、`SubsetTests` 6 件を足した。ランダム編集の合成の本に subset の塊（14 番、`rng.Next(16)` に。13 番は前から複数の元の表の手）。Soro-Lab の `kits/` は Lab のセッションの仕事。
  - **確かめたこと**: 全テスト 2,317 件が Release と Debug で通った（下の直しの後にもう一度）。r91 の本を subset に書き換えて実物のログで CLI（check 3 つ ✓）。`Check-Xlsx` は subset の本（ピボットの subset、`count(失敗)` ほか）の 20 個が一致（subset の行の表は値のシート）。e2e（`npm run build` の後 `-Build`）は ALL PASSED。色付けの正規表現は node で `subset 名前` に当たる（画面では見ていない）。`soro check "samples/**/*.soro"` は読めない本なし（外れる 2 冊は前からの見せるための check）。
  - **ランダム編集 472〜477 で前からの食い違い 1 つ（476 番、`samples/support/reading.soro`）を見つけて直した**: 列を消しても、外れた check の文が消えた列の言葉を言い続けた（`FirstCounted` が見せる列の並びを記録していなかった → `ShownOf`）。直した後 476 は 3 通りとも一致。subset の塊が一度も出ていなかった（13 番は前から使われていた）のを手順の記録で見つけて 14 番に直し、**478〜483（78 件 × 6 回 × 24 手、24 分）は全部一致**（orders で subset の塊が 18 回出たことを記録で見た）。**次は 484 から**。
  - **見ていないもの**: VS Code の画面（補完の窓の `subset`、色）、VSIX の作り直し、`ScalingProbeTests`（subset は `hidden col` と表から作る表の組み合わせで、新しい道は無い）。
  - **コミットは `4446842`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `subset` と新しい手引き・断りが見える。
  - **次の候補**: 新しい試用（r92）で、条件に名前を付けるとき `subset` が手引きから書かれるか、`count(名前)` と `where 名前` を書き分けるか、群の中で SR216 に当たるか。`flag` の提案が止むか（止まなければ、何が残った不満かを読む）。
  - **続けて（同じセッション）**: 利用者の問い「subset の名前に対して、名前.列名 のようにできるの？」から、表の行の中の裸の `失敗.時刻` の断り（SR209 が「名前を変えよ」と誤った案）を SR207 に（`cc10e2f`、push 済み・CI 緑）。続けて「around を subset で書けるようにできるの？すべきではないの？」→「良い」: **行ごとの `around` も時点の集まりを取る（DESIGN §11.350）**。カンマの並び、表の名前（subset も）、`表.時刻の列`。`Eval` の `OfManyMoments`・`AroundMany`・`TimesAsMoments`（`Remember`/`Recall`）・`WindowOf`、パーサーの中だけの `moments(…)`。速い道は時点 1 つだけを取る。`AroundMomentsTests` 3 件、全テスト 2,320 件が Release と Debug で通った。ランダム編集 484〜489（78 件 × 6 回 × 24 手、23 分）は全部一致。MCP サーバーは配置し直した。
  - **続けて: 時点の読み方を 1 つに（§11.350 の続き、利用者:「続けて」）**。`MomentTimes` が唯一の読み方（表・ピボットの `where` と問いの `About` も、`ExprParser.MomentList` で式にしてから）。`(T where C).列` も行ごとの `around` で取れる（パーサーの中だけの `rowsKept`）。文面: `around soon` は「unknown name 'soon'」、括弧の中の誤りは「cannot read the moments …」。**ランダム編集 490〜495 で前からの食い違い（495 番、`incident.soro`）を見つけて直した**: 名前の前読みが結合の列の並びを記録していなかった（`PathWrong`、`JoinedNamesTests`）。直す前の版（`c8d8547`）でも同じに食い違うことを別の作業ツリーで確かめた。直した後、495 は 3 通りとも一致、全テスト 2,321 件が Release と Debug で通り、**ランダム編集 496〜501（78 件、20 分）は全部一致**。
  - **続けて: 文字の入口を無くした（§11.350 の終わり、利用者:「進めて」）**。表の `where` の `around` は本を読むときに `ExprParser.Around` で式にする（`TableDecl.Around` は式。読めない句はその行の SR111、前は SR233）。書き方の誤りの案内はパーサーの中（subset でも出る）。`About` は式を受け取り、問いは時点と窓の文字をこの入口に渡すだけ。`WindowOf` の断りは読めない方の長さを言う。全テスト 2,321 件が Release と Debug で通り、**ランダム編集 502〜507（78 件、21 分）は全部一致**。
  - **続けて: 残り 3 つ（利用者:「残りをやって」、§11.350 の終わり）**: 時点の表で時刻のセルが誤りの行を言う（黙って飛ばしていた）。実物の OneDrive のログで subset・表の `where`・集計・問いの 4 通りが同じ数（24 と 9）、本の計算 2.2 秒。ランダム編集に `around` の集まりの塊（15 番、`rng.Next(17)`。一時的に固定して全見本 2 回ずつ一致を見た）。**ランダム編集 510〜515 で前からの食い違い（510 番、`samples/estimate`）を見つけて直した**: 列が無いと言う文の添え書き（`MadeOf`）がピボットの宣言を読んだと記録していなかった。直した後、全テスト 2,322 件が Release と Debug で通り、ランダム編集 516〜521 は 78 件のうち 77 件が一致。
  - ~~直していない前からの食い違い~~ **直した（次のセッション、§11.351。下）**。以下は直す前の記録。（516〜521 の 520 番、`samples/estimate`、"open" の 1 通りだけ）: エディタで開いた版で「3 編集前に戻す」（手順 12）の後、`明細.役割`（型 `: 単価表`、単価表に `key` が 2 行）の SR211 の所見が、増分の本は「[4 rows」、開き直した本は「[3 rows」。今日の変更の前（`c8d8547`）でも同じ手順で同じに食い違う（"outline"・"disk" は一致）。原因は追っていない。**再現**: `SORO_FUZZ=1 SORO_FUZZ_STEPS=24 SORO_FUZZ_FROM=520 SORO_FUZZ_ONLY=1,5,7,8,10,12`、`--filter "FullyQualifiedName~RandomEditTests&DisplayName~estimate"`。**次は 522 から**。
  - **コミットは `5fdaec4` まで**（push していない。`cc10e2f` の後の 4 つ: `119d4ef`・`8d0c152`・`ebef707`・`5fdaec4`。push した `cc10e2f` の CI は 3 つの OS と拡張とも緑）。MCP サーバーは `5fdaec4` で配置し直した。

- **2026-12-20、その次のセッション: 520 番を直した（DESIGN §11.351、`defa126`）**。始めに見たこと: CI は緑（`cc10e2f` まで）、未 push は `119d4ef`〜`7dbf651` の 5。
  - **訳**: 見当（「戻す」と所見のまとめの記録漏れ）は外れた。単価表の `where` が行を選ぶ間に `f_2` → `役割別` → `明細.単価` → 型の列 `役割 : 単価表` と読み、まだ鍵の入っていない単価表を引いて SR211 にしていた（型の引き当てだけが `Built` を見ていなかった）。そのとき読まれた行だけが誤りになるので、数が計算の順で変わった。ほかの所と同じく `Unmade`（SR215、`Loose`）に。
  - **確かめたこと**: `UnmadeRefTests` 2 件（直す前の版で 2 件とも落ちる）。520 番は 3 通りとも一致。全テスト 2,324 件が Debug で通り、Release は `SeventyFourthTimeTests` の時間の 1 件だけが全体の負荷で落ち、単独で通った（前からのもの）。`soro check "samples/**/*.soro"` に SR211・SR215 は無い（外れる 2 冊は前からのもの）。**ランダム編集 522〜527（78 件 × 6 回 × 24 手 = 468 回、31 分）と 528〜533（468 回、47 分: 機械がほかの仕事で混んでいた）は全部一致。次は 534 から**。
  - 古い気づき「Excel への書き出しで `first(表 where … sort …)` の理由の文が『the name … is not known』」（§11.257 の回）は、もう起きない: `first`・`last` は `sort` を取らなくなり（§11.258）、`first(…)`・`largest(…)` の列は「picks one row, which has no plain Excel formula here」と言う（CLI で見た）。
  - **見ていないもの**: e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。MCP サーバーは配置し直していない（直しは輪のある本の所見の文だけ）。
  - **次の候補**: 新しい試用（r92）があれば受ける: `subset` が手引きから書かれるか、`count(名前)` と `where 名前` を書き分けるか、`around` の集まりが使われるか、`flag` の提案が止むか。

- **同じセッションの続き: 静かな窓で `ScalingProbeTests` を測った（DESIGN §11.352、`adad09d`）**。利用者:「今静かなので測って」（CPU 0〜5%）。
  - **前からの宿題は済み**: compare の 2 行、`rank`・`last N`、`during ピボットの行`（行を足した）、`this.` の行、`around` はどれも行に比例。比が 6 倍を越えた 4 つは 16,000 → 64,000 行で 3.5〜4.7 倍（小さい ms のぶれ）。
  - **見つけて直した**: subset の行を時点にする `count(where … around 失敗 within 1min)` が行 × 行（4,000 行 4.35 秒、16,000 行は 25 秒で終わらない）→ `OfItsRows` が表の行の時点を「尋ねる行に依らない」と見て 1 度だけ数える（26 ms、64,000 行 0.4 秒）。§11.350 から。
  - **確かめたこと**: `AroundMomentsTests` 1 件、全テスト 2,325 件が Debug と Release で通った、ランダム編集 534〜539（468 回、35 分）は全部一致。**次は 540 から**。MCP サーバーは配置し直していない（速さだけ）。

- **同じセッションの続き（利用者:「上手に実装できた？残課題は？」→「続けて」）**:
  - **§11.352 の守り**: `around` の表の行の時点を 1 度だけ数えることを、ふだんのテストで見る（`AroundMomentsTests` の 8,000 行の時計: 直した後 0.4 秒、直す前 41.7 秒で落ちる。`51b1fcb`）。
  - **§11.351 の根本（`cea0a03`）**: 最初の見立て（単価表の `where` が読む輪）は誤りで、輪は無かった。作る順を決める `ReadWhileMade` が列の型の表（`col 役割 : 単価表`）を数えず、ピボットが単価表より先に作られていた。数えるようにして、520 番の本は誤りなく計算できる（SR310 は `where` に残らない行だけ）。本当の輪は今までどおり SR215 の文。`UnmadeRefTests` 3 件。
  - §11.352 の `!SaysThis(kept)` は消した（外しても `this.` を書いた本の文面まで同じ: 時点の条件は 1 度だけ読まれ、そこの `this.` は断られる）。§11.351 の `Unmade` の守りは残す: ピボットを本の先に書いた本当の輪で効く（無ければ SR211 の誤った文）。~~前からの小さな言い違い~~ **直した（`cef925e`、利用者:「前からある小さな言い違いを直して」）**: 輪で作れなかった表（`table 甲 from 乙` / `table 乙 from 甲`）を型にした列が SR211「needs exactly one key column」と言っていた → 表に印 `TableData.InRing`、型の列は SR215「'甲' is not made: …」。`UnmadeRefTests` 4 件、全テスト 2,328 件が Debug と Release で通った、**ランダム編集 546〜551（468 回、33 分）は全部一致。次は 552 から**。
  - `SeventyFourthTimeTests` の時計を 20 → 40 秒に（Release の全テストの中で 21 秒、今日 2 度。直す前は約 50 秒）。
  - **確かめたこと**: 全テスト 2,327 件が Debug で、Release は時計の 1 件（上で直した）を除いて通り、それも単独で通った。`soro check "samples/**/*.soro"` は前と同じ（外れる 2 冊は前から）。**ランダム編集 540〜545（468 回、38 分）は全部一致。次は 546 から**。MCP サーバーは配置し直していない。

- **2026-12-20、その次のセッション: 92 回目の試用（Lab の `trials/r92_20261220`、OneDrive の setup ログの実物）。DESIGN §11.353。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI は `daca0be` の走りが途中（その前は緑）。利用者（41 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r92 は `subset` を手引きから 5 つ書き、**`flag` の提案は止んだ**。断り 2、問い 14、ページの check 1 つ ✓。
  - **入れたもの**: (1) **不具合: subset の表自身の行の上で、集計の頭の subset の名前が見せない列と読まれ SR216 で断られた**（`all(logs where 単独更新, any(設定コピー失敗 by 元))`、logs の `col n = count(失敗 by 元)`。`all(単独更新, …)` では通った）。名前の前読み（`Workbook.Names.cs`）も評価と同じ `Valued` で見る。(2) 問いの答えの `has any` の語の数は `top` の前の全部、頭の行は「8 of 58 rows the question keeps (`top 8`), of 16,058」（`RowsOf` の `out beforeTop`）。(3) **「Opened in VS Code」は `code` を起こせただけで言っていた** → `code` の終わりを 5 秒まで待ち、終わり方を言う（`BookTools.Open(path, command)`）。手引き: `tasks` の subset の項に「判定だけの真偽の列も subset」、`GUIDE_FOR_LLM` の VS Code の 1 文。
  - **しなかったもの**（訳は DESIGN）: `all(T by 元, …)`（5 回目）、`by K of ROW`、overview の「Nobody wrote」を束で間引くこと（試して戻した: 律動が混ざったログで 1 つの閾値は立たない）。
  - **答えが変わる本**: 無い（(1) は前は断られた式が通る）。問いの答えの頭の行が変わる（`top` で切ったとき）。
  - **確かめたこと**: `NinetySecondTimeTests` 3 件（(1) は直す前の版で落ちることを見た）、頭の行を見ていたテスト 3 件を直した。全テスト 2,331 件が Debug と Release で通った。r92 の本の写しと実物のログで CLI。MCP の `soro-dev` は `SORO_NO_OPEN=1` で走るので、VS Code を開く道は偽の `code`（.cmd・.sh）のテストで見た（実物の VS Code では見ていない）。**ランダム編集 552〜557（78 件 × 6 回 × 24 手 = 468 回、35 分）は全部一致。次は 558 から**（名前の前読みを変えたので回した）。**見ていないもの**: e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。
  - Lab の `trials/README.md` に r92 の行を足した（Lab の commit はしていない）。
  - **コミットは `507b3fe`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい答え・手引きが見える。
  - **次の候補**: 新しい試用（r93）で、条件だけの列を `subset` に書くか、`all(… any(… by 元))` が断られずに通るか、VS Code を開いた文が正しく伝わるか（実物の `code` の終わり方を初めて見る）。
  - **続けて（同じセッション、利用者:「提案 2 が繰り返し提案されるのはなぜだろうか」→ 訳と勧め →「良い」。DESIGN §11.353 の 4・5）**: (4) **黙って誤る不具合**: 別の subset の表の行の上（`all(単独, any(失敗 by 元))`）で、元の表から受け継いだ見せない列の写し（`ColumnKind.Linked`、宣言なし）を真偽の列と読み、失敗の無いファイルがあっても true だった → `Workbook.OfSubset` が写しをたどる（`Valued`、SR207、`GridEditor.Unhide`）。(5) **全称の条件が尋ねる行を 1 つのキー `by K` でだけ読むとき、外れをキーの単位で言う**（「not so of 1 元 of 15 (3 rows); the first, 元 "b.log", at …」。`Failing` → `ByKey`・`ByKeySaid`）。文法は変えていない。手引き `tasks` の全称の行に 1 句。`NinetySecondTimeTests` は 4 件。全テスト 2,332 件が Debug と Release で通り、**ランダム編集 558〜563（468 回、32 分）は全部一致**。
  - **続けて: ランダム編集を並べて回す（利用者:「もっと短い時間で回せると良い」→「良い」）**。1 本のプロセスで 24 コアの 1〜2 しか使っていなかった。`TestDirs` をプロセスごとのフォルダに、`RandomEditTests` に `SORO_FUZZ_SHARD=k/N`（本 × 持ち方 × 回の組を分ける: 本と持ち方だけで分けると many rows の 3 つが 9 分、ほかが 2 分だった）、`tools/Run-RandomEdits.ps1`。564〜569（本と持ち方で分けた版、12 分）は全部一致、**570〜575（回まで分けた版、6 分 45 秒）で 573 番の 4 件が食い違った**: `incident.soro`・`timeline.soro`・`reading.soro`・`case-0412.soro` の "open"。**直す前の版（`daca0be`、別の作業ツリー）でも同じ 4 件が落ちる: 前からのもの**。**直した（DESIGN §11.354、利用者:「続けて」）**: ディスクから読む `CsvFile` が区切りを決める見本を偶数バイトに丸めていて（UTF-16 のための丸めをどの文字コードにも）、長さが奇数の UTF-8 のファイルでは最後の改行が落ち、最後の行が数えられなかった。タブの見出しの下にコンマの行が 1 つの CSV が、ディスクからはタブ、エディタではコンマで読まれた。最初の見当（エディタの木が区切りを読み直さない）は外れ。`OpenFileSignTests` に 3 通り。全テスト 2,335 件が Debug と Release で通り、**ランダム編集 570〜581（8 並列、936 回、13 分）は全部一致。次は 582 から**。**道具の注意**: `Copy-Item` で直したファイルを戻すと古い時刻のままで、Debug のビルドが「最新」と見て直す前の版のまま走った（時刻を今に直して回し直した）。`TestDirs` を変えた後の全テスト（Debug）は 2,332 件のうち `IncrementalBookTests.What_a_version_given_up_made_to_the_end_is_taken_by_the_next` の 1 件だけが落ち、単独では 3 回とも通った（取り消しを 2・4・8… ms で投げる時間のテスト: 負荷で揺れる）。

- **2026-12-21、次のセッション: 2026-12-21 のコードレビュー（`~\Downloads\soro-latest-review-20261221.md` を Lab の `reviews/20261221-7db4112/` に置いた。DESIGN §11.355）**。始めに見たこと: 作業ツリーはきれい、CI は緑、未 push は無い（`7db4112` まで push 済み）。
  - **直した・決めたもの**: 高 1〜6 と中 7・8・12〜18（項目ごとの状態は Lab の `status.md`）。芯: 条件の「残り」の覚えの鍵に部分の印（`PartsChosen`）、値の同一性 `Identity`（`=` に合わせる。ピボットの `GroupKey` も）、計算列の型は種類まで見る、時の言葉の時刻でない種類は SR303、ピボットの行の `at` は全部の入口で SR208（`Place`）。MCP: roots を名乗って答えないクライアントは書かない、読みは絞らない（SECURITY-REVIEW に訳）。Release はタグと CHANGELOG の版を比べる。
  - **残り**（DESIGN §11.355 の「直していないもの」）: 中 9（主張の派生表の形: 表の `where` とリンクを辿る作りで）、10 の空と空の文字、11（`gap usual` の中央値）、19（e2e を CI に）、低の全部。
  - **確かめたこと**: `ReviewOf1221Tests` 9 件（高 1 は直す前の版で 2、直した後 1 を CLI で見た）、手引きのコード片のテスト（古い書き方を一時的に入れて落ちるのを見た）。全テスト 2,345 件が Debug と Release で通った。**ランダム編集 582〜587（8 並列、468 回、7 分）は全部一致。次は 588 から**。**見ていないもの**: e2e・VSIX（拡張は触っていない。言語サーバーの能力に 1 行）、`Check-Xlsx`（書き出しの式は触っていない）、`ScalingProbeTests`（速い道は誤りのときに行ごとへ渡すだけ）、MCP の実物（roots を名乗って答えないクライアント）。
  - **コミットは `91bade7`**（push していない）。MCP サーバーは配置し直していない。
  - **続けて（同じセッション、利用者:「続けて」）**: 中 9（`KeptSources`）・10（`GroupText` を §11.52 に）・11（`gap usual`）と低の一部（`stdev`/`var`、fit の重み、LSP の `exit`・`%3A`、CLI の `--`・`query --rows`）。全テスト 2,350 件が Debug と Release で通った。**ランダム編集 588〜593 は 3 件（590 番、`measure.soro` の 3 通り、手順 1・13・14）が食い違った: 今日の直しの前の `7db4112` でも同じに落ちる、前からのもの**（`振り子` の `where 二回目 = 20.13` で行が全部誤りとして外れた後、行を 1 つ消すと、増分の本だけが fit `直線` の SR308「no row has both」を言う。まだ直していない。再現: `SORO_FUZZ=1 SORO_FUZZ_STEPS=24 SORO_FUZZ_FROM=590 SORO_FUZZ_ONLY=1,13,14`、表示名が切れるので `--filter "FullyQualifiedName~RandomEditTests"` で全部の本を回して measure を見る）。**次は 594 から**。
  - **その次の続き（利用者:「続けて」）**: 590 番を直した（表の `sort`/`where` が fit を読む輪を形で決める `ShapeReads`、`FitInARingTests`）。ブリーフ 4-1 の「辿れない形は ✓?」（`SaysSource`）。1-2 の「0 行」は直すものが無かった。全テスト 2,351 件が Debug と Release で通り、**ランダム編集 594〜599（468 回、7 分）は全部一致。次は 600 から**。DESIGN §11.355 の「その次の続き」。
  - **残り**: 低の一部（subset の群の断り、`and`/`or`、`runStart`/`runEnd` の端、対の `by` の失敗、ピボットの値の順、依存の固定・SBOM、`package.json` の版）、中 19（e2e を CI に）、主張の `join` の先。**`cba25db` で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に今日の直しが見える。
  - **利用者から追加のブリーフ**（`~\.claude\uploads\…\soro-review-fix-brief-20261221.md`、同じレビューを直す人向けにしたもの）。★の 3 つは、こちらで決めて実装したものを利用者が「このままで良い」と決めた（2026-12-21）: 日と 00:00 の日時はグループ化で同じ値（`=` に合わせる）、MCP の読みは roots で絞らない（SECURITY-REVIEW に訳）、空の時刻は「時刻なし」（時刻でない種類だけ誤り）。

- **2026-12-21、次のセッション: レビューの低の 3 つ（DESIGN §11.355 の「その次の続き（次のセッション）」）**。始めに見たこと: 作業ツリーはきれい、CI は緑、未 push は `89eebcc` までの 6、新しい試用は無い、Lab の `feedback/open/` は F0018 だけ。
  - **直したもの**: `runStart`／`runEnd` の端の行（時刻の列の文字を誤りに）。**窓と対の `by`・`where` の失敗は、それが答えに入りうる行だけの誤り**（`WindowRows.Unknown`、`WindowGroups`、対の `EndRow`・`BegunNext`・`PairStarts`、`TableDecl.PairTimeRead`）: 前は誤りのセル 1 つで窓・対の全部の行が誤りだった。ピボットの値の順（空と誤りを後ろに）。
  - **確かめたこと**: `ReviewOf1221Tests` に 5 件（直す前の版で 4 件が落ちるのを見た。ピボットの 1 件は後から足した）。`ReviewOf1217Tests` の 1 件は期待を直した（訳は DESIGN）。全テスト 2,356 件が Debug と Release で通った。**ランダム編集 600〜605（8 並列、7 分）は全部一致。次は 606 から**。**見ていないもの**: `ScalingProbeTests`（失敗の無い表の道は前と同じ `GroupRows` が先。失敗のある表の群の索引は 1 度だけ作る）、e2e・VSIX・`Check-Xlsx`（触っていない）、MCP サーバーは配置し直していない。
  - **続けて（利用者:「続けて」）: 依存の固定と、リリースのチェックサム・来歴・SBOM**（DESIGN §11.355 の同じ節）。`packages.lock.json` を 7 つ（`Directory.Build.props` の `RestorePackagesWithLockFile`、`CI` で locked mode、出すプロジェクトに 8 つの `RuntimeIdentifiers`）。`release.yml` に最後のジョブ `sums`（`SHA256SUMS`、`attest-build-provenance`、`sbom-action`）。RELEASE・SECURITY-REVIEW・CHANGELOG に書いた。**パッケージを足す・版を変えたら `dotnet restore Soro.slnx --force-evaluate` で lock を作り直してコミット**（忘れると CI が NU1004）。**次のタグの後に見ること**: `sums` のジョブが通るか、Release に `SHA256SUMS` と `soro-v<版>.spdx.json` があるか、`gh attestation verify` が通るか（手順は RELEASE.md の 5）。**XML の注意**: `Directory.Build.props` の注に `--` を書くと XML として読めず、restore が理由を言わずに落ちる（「RestoreTask から false」、TargetFramework が空）。
  - **残り（低）**: subset の群の断り、`and`／`or` の決まる側、`package.json` の版（利用者の判断）、Authenticode の署名（利用者の Azure）、中 19（e2e を CI に）。
  - **静かな窓で測った（利用者:「今静かなので測って」、CPU 1〜5%）**: 最初の形は群 × 失敗の行だった（`by` が 10 行に 1 行失敗する対が 64,000 行で 15 秒、14.4 倍）。所属の分からない行を窓ごとに 1 度だけ作って群で共有し（`UntoldOf`・`WindowRows.Across`、二分探索）、`BegunNext` も二分探索に: 473 ms（3.0 倍）。`ScalingProbeTests` に 6 行（失敗のある窓・`where`・対・`end next` の対）。`ReviewOf1221Tests` に `sort` の窓の場合。全テスト 2,356 件が Debug と Release で通った。**ランダム編集 606〜611（8 並列、8 分）は全部一致。次は 612 から**。残る形: `among`（行の集まりに絞った窓）は前から群ごとに走査（DESIGN）。
  - **push した（2026-12-21、利用者の指示でこちらから: `7db4112..0825898`）**。CI（`50704402699`）は Windows・Ubuntu・macOS のテストと拡張の 4 つとも緑: locked mode の復元は CI の SDK でも通った。push の答えに「This repository moved: `https://github.com/yotsuda/Soro.git`」（remote は小文字の `soro` のまま。リダイレクトで通る）。
  - **続けて（同じ日、次のセッション）: 中 19、拡張の e2e を CI に**（DESIGN §11.355 の「中 19」）。`ci.yml` のジョブ `e2e`（windows-latest）が、最新の安定版の VS Code を zip から展開し、`tools/Test-Extension.ps1 -Build -CodeExe <Code.exe>` で走らせる（`-CodeExe` は新しい引数）。手元で同じ手順で全部通った。**push の後に `gh run list` で `e2e` のジョブを見る**: 赤なら `gh run view <id> --log-failed`（ランナーで VS Code の窓が開けない・クリップボード・時間切れ、のどれか）。製品のコードは触っていない（テスト・ランダム編集は回していない）。
  - **低の `and`／`or` の決まる側**（利用者が案 C を選んだ: DESIGN §11.355 の「低: `and`／`or` の決まる側」）: 片側が形で真偽でないもの（定数、算術の式）は、式を読むときに SR111 で断る（`ExprParser.Truth`）。行でしか分からない数の列は今までどおり行で SR303。`ReviewOf1221Tests` 6 件（直す前の版で 5 件が落ちた）。全テスト 2,362 件が Debug と Release で通った。`soro check "samples/**/*.soro"` は読めない本なし（よく終わらない 2 冊は見せるための check の外れ）。ランダム編集・e2e・`Check-Xlsx` は回していない（パーサーが形を断るだけ。増分・拡張・書き出しは触っていない）。MCP サーバーは配置し直していない。続けて **subset の群の断り**（DESIGN §11.355 の「低: subset の群の断り」）: 断るのは名前だけの `count(エラー)` ほか、条件つきの `count(エラー where …)` は表として読む（`count(logs where …)` と同じ）。勧めの文を書ける形に（`sum(エラー.COLUMN)`）。全テスト 2,363 件が Debug と Release で通った。**レビュー 2026-12-21 の残りは、利用者の判断のもの（`package.json` の版、Authenticode）だけ**。
  - **道具の注意**: `Copy-Item` で戻したファイルは元の時刻を持つので、`dotnet test` が作り直さず古い DLL で走る（この回、Debug で 5 件の偽の失敗）。写しから戻したら時刻を今にする。

- **2026-12-21、その次のセッション: 93 回目の試用（Lab の `trials/r93_20261221`、OneDrive の setup ログの実物）。DESIGN §11.356。足した語・消した語は無い（集計と窓の `by` の後ろに式が書けるようになった）**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `8d2ce40` までの 5。利用者（42 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r93 は断り 0、問い 12、ページの check 2 つ ✓。
  - **入れたもの**: (1) **集計と窓の括弧の中の `by` は式を取る**（`first(ログ where hr is not empty after this.時刻 by find(内容, "WebClient({})"))`、`prev(x by 時刻.date)`）。§11.342 の `sort: 式` と同じ見えない列 `by: 式` を、たどる表と尋ねる行の表に作る（`ExprParser.KeyedBy`、`BookParser.SortColumns`、`BookParser.Worked`・`Said`）。`this.` と集計は SR111。合わせて、見えない列を表とその表から作った表の両方に作ると SR204 になった前からの穴（`sort:` も）を、集めてから元の表だけに作る形で直した。(2) **SR287 を拾った行にも**: `first`・`last`・`largest`・`smallest`・`only` が条件つきで拾う行の写し（1 つの式の中の 2 度も）、印がその行なら写し 1 つでも名前を言う。`first(T)` だけは名前と同じなので言わない。(3) **SR298**: ページの「いずれも」「すべて」「毎回」ほかの全称の文が、段落に check なしでデータを引用したら（推測・「ほとんど」の文、見出し、引用符の中は除く）。(4) VS Code の 9009 を「VS Code was not found」と言い、標準エラーを 1 行に。手引き: `tasks` の check の段（文が主張を言う・言わないの 2 並び）、`write` の `by` の 1 句。(5) **前からの不具合: キーの輪で Stack overflow**（ランダム編集 612 番の orders.soro、直す前の `8d2ce40` でも落ちた）: 互いを型にするキーの表で、行を文字と比べるとキーをたどり続けてプロセスごと落ちた → `KeyOfRow` が会った行に戻れば止まる（SR303）。
  - **しなかったもの**（訳は DESIGN）: `by 元 of ROW`（4 回目）、`level` での取り出し（5 回目）、`!=` の info、overview の束の沈黙。対の `by` の行に式（求められてから）。
  - **答えが変わる本**: 無い。所見が増える（SR287、SR298）。
  - **確かめたこと**: `NinetyThirdTimeTests` 5 件。r93 の本の写しと実物のログで MCP の `soro-dev` と CLI。試用の本と見本を全部 `soro check` して SR298・SR287 の出方を見た（SR298 は「ほとんど」を外した後 4 冊 6 文、どれも本当の全称。SR287 は r93 の 1 件）。全テスト 2,368 件が Debug と Release で通った。**ランダム編集 612〜617（8 並列、6 分）**: 最初の回で orders.soro の 612 番が 3 通りとも Stack overflow（上の (5)、前から）。直した後は全部一致。**次は 618 から**。**見ていないもの**: e2e・VSIX（色付け・補完で `by` の後ろの式）、`Check-Xlsx`（`by:` の列を Excel が式で書くか）、実物の VS Code で 9009 の文。
  - Lab の `trials/README.md` に r93 の行を足した（Lab の commit はしていない）。
  - **コミットは `8d2ce40` の後の 1 つ（§11.356）**（push していない。未 push は全部で 6）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に式の `by`、SR287・SR298、新しい手引きが見える。
  - **次の候補**: 新しい試用（r94）で、SR298 が出すぎないか（全称の文に check を付けるか、言い方を弱めるか）、SR287 の勧めどおり `mark` に名前を付けるか、式の `by` が手引きから書かれるか。

- **2026-12-21、その次のセッション: 94 回目の試用（Lab の `trials/r94_20261221`、OneDrive の setup ログの実物）。DESIGN §11.357。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `ae8bff8` までの 6。利用者（43 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r94 は断り 1、問い 13、ページの check 3 つ ✓、`subset` 9 つ。
  - **入れたもの**: (1) **別のファイルの印を答えの印の行で言う**（`mark 復帰 = first(… after 最後の失敗)` が別のファイルの行を拾ったとき「of another file than 最後の失敗, …: Of the same file, and 元 = 最後の失敗.元」。所見ではない: `Workbook.MarkOfAnotherFile`、`TextReport`）。(2) 答えの表ごとの「not shown」に subset を並べない。(3) **SR298 は文ごと**（同じ段落の別の文の check では黙らない。すぐ後の check だけの文は持つ。引用・コードの中で文を切らない）、語に「どちらも」「両方」「both」、言わない語に「ほぼ」。(4) **overview に「The files, each a run」**（`filename` が文字の列を読み、`file()` の列があるとき: 種類ごとのファイル数・最初・最後・件数・Warn以上と、ファイルを行にするピボット `rows 元, 種類` とその上の `all(実行 where …, 失敗 > 0)`）。手引き `tasks`: subset の中の subset（`subset 成功 where 試行 and …`）、ファイルを行にした全称。
  - **しなかったもの**（訳は DESIGN）: `after 印 same 元`（`by K of ROW` の 5 回目）、字下げの subset、長い check の info、`logs.files`、SR268 の「つ」と「1 件だけ」、`around` の既定の列。
  - **答えが変わる本**: 無い。SR298 が増える（試用の本と見本 142 冊で 5 冊・8 文 → 10 冊・17 文。増えた文は全部読み、本当の全称の文だった。境目は r87 の 33 行の言い直し 1 つ）。
  - **確かめたこと**: `NinetyFourthTimeTests` 4 件。r94 の本の写しと実物のログで MCP の `soro-dev`。全テスト 2,372 件が Debug と Release で通った。**見ていないもの**: ランダム編集（増分の作りは触っていない: 答えの文・overview・ページの見回りだけ。**次は 618 から**のまま）、e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）。
  - Lab の `trials/README.md` に r94 の行を足した（Lab の commit はしていない）。
  - **コミットは `ae8bff8` の後の 1 つ（§11.357）**（push していない。未 push は全部で 7）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に印の注・overview の節・SR298 の文ごと・新しい手引きが見える。
  - **次の候補**: 新しい試用（r95）で、印の注を見て `元 = 印.元` を足すか、overview の勧めのピボットで実行ごとの全称を書くか、SR298 が出すぎないか。

- **2026-12-21、その次のセッション: 95 回目の試用（Lab の `trials/r95_20261221`、OneDrive の setup ログの実物）。DESIGN §11.358。消した語は裸の `{{ check 名前 label }}`（`show label` に）、足した語は無い**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `d2a69ab` までの 7。利用者（44 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r95 は書き直し 0、呼び出し約 20、ページの check 4 つ ✓、`subset` 8 つ。
  - **入れたもの**: (1) **`{{ check 名前 show label }}`**（印の横に何を見せるかは `show` の 1 つの席: `show`・`show "件"`・`show label`。裸の `label` は断って `show label` を言う。補完も）。(2) **SR299**（情報）: `level` の印の文字で始まる `find`（`find 内容 "!ERROR! ({コード:hex})"`）は、その重さの行しか埋めない。ほかの重さの行が同じ形を書いて列が空なら、2 つの印が共通に終わる文字からの `find 内容 "! ({コード:hex})"` を勧める（`Workbook.FindOfLevel.cs`）。(3) SR268 が「それぞれ」「各」「ずつ」「each」の数に、群のピボットと `{{ only(回数.回) }}` を勧める。(4) **フォルダの inspect の下書きが `folder "%LOCALAPPDATA%/…"`**（`Workbook.Portable`。前は丸ごとのパスで、proposeBook の所見に言い直された）。手引き `tasks`: `col 版 = only(版)`、「それぞれ 4 回」の行、`level` の行に SR299 の 1 句。
  - **しなかったもの**（訳は DESIGN）: `level` での取り出し（6 回目）、`subset … marked`、表の `apart by file()`、`each(…)`（`only` で書ける）、`{x}?` の注、早見表。
  - **答えが変わる本**: 無い。読めなくなる本: 裸の `label`（r87〜r95 の本。見本・Lab の `kits/` には無い）。所見が増える: SR299、SR268 の文。
  - **確かめたこと**: `NinetyFifthTimeTests` 4 件、期待値を直した 3 ファイル。r95 の本の写しと実物のログ（CLI・MCP の `soro-dev`）で SR299 1 件（WARNING 16 行）、勧めの `find` で空 0・所見なし。全テスト 2,377 件が Debug と Release で通った。**ランダム編集 618〜623（8 並列、7 分）は全部一致。次は 624 から**（新しい所見がセルを読むので回した）。**見ていないもの**: e2e・VSIX（補完の `show label` を画面で）、`Check-Xlsx`（書き出しの式は触っていない）。
  - Lab の `trials/README.md` に r95 の行を足した（Lab の commit はしていない）。
  - **コミットは `f0fcdd9`**（push していない。未 push は全部で 9）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `show label`・SR299・新しい SR268・下書きの `folder`・手引きが見える。
  - **次の候補**: 新しい試用（r96）で、`show label` が手引きから書かれるか、`level` のある表で `find` が印の共通の終わりから書かれるか（SR299 が出るか）、「それぞれ」の数に `only` が書かれるか。

- **2026-12-21、その次のセッション: 96 回目の試用（Lab の `trials/r96_20261221`、OneDrive の setup ログの実物）。DESIGN §11.359。消した形は、問い・ピボットの `where` の下の、どの行かを言わない窓と集計（断って書き方を言う）。足した語は無い**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `3ca86ef` までの 9。利用者（45 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r96 は断り 0、問い 13、ページの check 2 つ ✓。
  - **利用者と決めたこと**: 提案 1（問いの `where` の下の `prev` の既定、3 回目）は、意図が両方向にあった（§11.113 は残した行の走り、r90・r96 はファイルの直前の行）ので、既定を表全体にする案と曖昧な所を断る案を見せた。利用者「移行を考えずに一貫して使いやすいのはどちら」→ 断る案を勧めて進めた。提案 7（`hresult`）は利用者が「入れない」。
  - **入れたもの**: (1) **外の `where`（問い・ピボット）は式が読む行を変えない**。その下で、行の式の窓（`prev`・`next`・`runs`・`changed`…）と表を名指さない集計が自分の `where` を持たなければ断り、3 つの書き方を言う（`prev(logs.内容 by 元)`＝全部、`prev(内容 where … by 元)`＝残した行、`subset` に尋ねる）。`prev(logs.内容)` は表全体になった（前は表の名前を無視して残した行）。横の鍵の窓（`rows 発信, runs(…)`）は群の行のまま（§11.114）。集計だけの問いは残した行のまとめのまま。ページの SR295 と答えの注（§11.333・§11.346・§11.348）は消した。(2) **前からの不具合**: ピボットの `rows` の名前の無い式の中の `=` を名前の `=` と読んでいた。(3) **VS Code が 9009**: cmd.exe が PATH から見つけた .cmd の `%~dp0` を走らせた所のフォルダにする不具合で、`code.cmd` が `C:\Users\…\..\Code.exe` を探していた（この機械で再現）。`BookTools.OnPath` で丸ごとのパスを渡す。(4) 手引き: Runs の段を subset の形に、`tasks` の「When did it run?」の 1 人の書き手、`countDistinct(runs(失敗.時刻 gap usual))`、`only(失敗.時刻.date)`。overview の主張のピボットは `rows runs(時刻 gap usual where …)`。
  - **しなかったもの**（訳は DESIGN）: `only(count(T by K))`、まとまりの数の語、`next file`、`subset … marked`（2 回目）、`hresult`、下書きの `pid`・`tid`、手引きの最短の手順。
  - **読めなくなる本・答えが変わるもの**: ピボットの `where` の下の `rows` の窓（`rows 区間 = runs(時刻 gap 5min)` ほか、SR110）。問いは断る。外の `where` の下で自分の条件を持つ窓・集計は、表の行と自分の条件の上に（前は残した行とも重ねた）。見本（`samples/`）に当たるものは無かった。Soro-Lab の `kits/` は Lab のセッションの仕事。
  - **確かめたこと**: `NinetySixthTimeTests` 3 件、期待値を直したテスト 17 ファイル（ピボットの `where` の下の `runs` に `where` を足したもの 11 ファイル、注の文を断りの文にしたもの）。全テスト 2,380 件が Debug と Release で通った。`soro check "samples/**/*.soro"` は前と同じ（外れる 2 冊は前から）。r96 の本の写しと実物のログ（MCP の `soro-dev`）: 断りの文、`prev(logs.内容 by 元)` で BITS の後 237 行（subset `BITS前Chk` と同じ数）、`countDistinct(runs(DL失敗.時刻 gap usual))` が 1。**ランダム編集 624〜629（8 並列、468 回、7 分）は全部一致。次は 630 から**（ピボットの `rows` の読み替えをやめたので回した）。
  - Lab の `trials/README.md` に r96 の行を足した（Lab の commit はしていない）。
  - **コミットは `3995382`**（push していない。未 push は全部で 10）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に新しい断り・手引き・`code` の呼び方が見える。
  - **見ていないもの**: e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない。ピボットの `rows` の式は書いたまま書き出す）、実物の VS Code が `code` の丸ごとのパスで開くこと（cmd.exe の同じ引数で `code --version` が通るのは見た）。
  - **次の候補**: 新しい試用（r97）で、断りの文から `logs.` か自前の `where` か subset を選べるか、ピボットで subset の形が手引きから書かれるか。

- **2026-12-21、その次のセッション: 97 回目の試用（Lab の `trials/r97_20261221`、OneDrive の setup ログの実物）。DESIGN §11.360。足した語・消した語は無い（`around`・`marked` の後ろに `where` を書けるようになった）**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `5c0a457` までの 11。利用者（46 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r97 は断り 0、問い 13（失敗 2: 句の順）、ページの check 2 つ ✓。**ページに誤りが 2 つ残ったまま ✓ で通った**（どちらも行を 1 つ指す式が別の行を指した）。r96 の断り（外の `where` の下の `prev`）には当たらず、`subset BITS直後 where prev(内容 by 元) has …` と書いていた。
  - **入れたもの**: (1) **印の注（§11.357）を名前の無い行にも**: `after last(DL失敗)` が別のファイルの行を拾えば、答えの印の行が言い、印の名前を勧める（`Workbook.MarkOfAnotherFile`・`Anchor`）。(2) **SR300（情報）**: 同じ文で `count(X where C)` と、C なしの `first`/`last(X)` の行が C に当たらないとき（名前で引いた行・群を選ぶ条件は見ない。`ExampleOutside`）。(3) SR298 は `{{ only(…) }}` の文を主張のある文と見る、`{{ check only(…) }}` の断りが「そのまま引用すれば主張」と言う。(4) **問いの `around`・`marked` の後ろの `where` を受ける**（どちらの順でも同じ問い。群の問いの `by` の前も）、`around` の後ろの `top`・`sort` は読まないことと書き方を言う。(5) **前からの不具合**: 問いの SR237 が、条件の中の括弧の `by`（`prev(内容 by 元)`）で切れて黙っていた（`MixedIn`）。手引き `tasks`: `changed(版 by 発信)` と訳、`around` と `where` の順の段。
  - **しなかったもの**（訳は DESIGN）: `after ROW … by 元`（6 回目）、`level` での取り出し（7 回目）、overview の束の沈黙。
  - **答えが変わる本**: 無い。所見が増える: SR300。減る: SR298（`only` の文）。`LogReadingTests` の 2 件は断りを期待していたので、同じ答えになることを見る形に直した。
  - **確かめたこと**: `NinetySeventhTimeTests` 5 件（直す前の版で 5 件とも落ちた）。r97 の本の写しと実物のログで CLI。試用の本と見本 145 冊の SR300: 初めの形は 2 冊（r93 は r97 と同じ誤り、r95 は群の条件で出すぎ → 外した）、外した後は r93 の 1 件。全テスト 2,385 件が Debug と Release で通った。**ランダム編集 630〜635（8 並列、468 回、7 分）は全部一致。次は 636 から**（SR300 がページの見回りでセルを読むので回した）。**見ていないもの**: e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（書き出しの式は触っていない）、MCP の `soro-dev`（核の変更だけ。CLI で見た）。
  - Lab の `trials/README.md` に r97 の行を足した（Lab の commit はしていない）。
  - **コミットは `3d676a6`**（push していない。未 push は全部で 12）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に印の注の広がり・SR300・`around … where`・新しい手引きが見える。
  - **次の候補**: 新しい試用（r98）で、`after last(X)` の印の注を見て `元 = 印.元` を足すか、SR300 が出すぎないか（「例」以外の引用で）、`around … where` が書かれるか。

- **2026-12-21、その次のセッション: 98 回目の試用（Lab の `trials/r98_20261221`、OneDrive の setup ログの実物）。DESIGN §11.361。足した語・消した語は無い**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `cc8aa88` までの 13。利用者（47 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r98 は断り 1（SR205）、問い 12、ページの check 5 つ ✓。
  - **決めたこと**: 提案の 4 つの語（`followed`・`rest`・`span`・`but first`）は、どれも今の文法で書けるものの 2 つ目の書き方なので足さず、手引き `tasks` の早見表に 4 行（`any(… after this within 1s by 元)`、`subset 残り where … and not (A or B)`、`max(T.時刻) - min(T.時刻)`、`all(T after first(T), 元版 = prev(先版))`）と `find` の段に 1 句。表の `show` の `at` は受けず（表の `show` は列の名前だけ）、SR205 の文が場所の見え方と `col 場所 = at` を言う。`around` の多くの時点の切り詰めが「`rows` 240 gives 30 of each」（500 行までなら「gives them all」）を言う。
  - **合わせて直したテスト**: `LogReadingTests.The_where_forms_pass_the_check_before_the_book_is_read`（§11.360 で足したもの）が、MCP の答えの最後の「answered in 0.02 s」まで比べていて、時間しだいで落ちた。最後の行を除いて比べる。
  - **確かめたこと**: `NinetyEighthTimeTests` 3 件、r98 の本の写しと実物のログ（MCP の `soro-dev`）。全テスト 2,388 件が Debug で通った（上の 1 件を直した後、そのクラスを回し直した）。全テスト 2,388 件が Release でも通った。**見ていないもの**: ランダム編集（増分の作りは触っていない: 断りの文と問いの文だけ。**次は 636 から**のまま）、e2e・VSIX・`Check-Xlsx`（触っていない）。
  - Lab の `trials/README.md` に r98 の行を足した（Lab の commit はしていない）。
  - **コミットは `9968986`**（push していない。未 push は全部で 15）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に手引きの 4 行・`at` の断りの文・`around` の文が見える。
  - **次の候補**: 新しい試用（r99）で、早見表の 4 行（`after this within … by 元`、`subset 残り`、`max - min`、`after first(T)`）が書かれるか、同じ 4 つの語がまた求められるか（求められたら、手引きで足りないのか、語が要るのかを見直す）。

- **2026-12-21、同じセッションの続き: 文章の語 `md` を `about` に（DESIGN §11.362）**。利用者:「本の md のキーワードが気に入らない。cover とか preface みたいな、もっと良い語はないかな」→ `about` を勧め →「良い」。`md` は消した（断りは知らない語の SR110）。パーサー・補完・色付け・`soro new`・見本 4 冊・テスト・e2e・手引き・FEATURES・CHANGELOG（0.4.0 の節）を直した。合わせて `docs/SUPPORT_LOGS(.ja).md` に残っていた §11.319 前のフェンスの形を直した。全テスト 2,388 件が Debug と Release で通り、e2e（`-Build`）は全部通った（補完の語の並びの頭が `about` に）。**`write` は 64,000 字の上限の際**: 3.5 に役を言う 1 句を足したら 41 字越えたので外した。ランダム編集・`Check-Xlsx` は回していない（文章の頭の語だけ）。VSIX は作り直していない（色付けは作り直すまで `md`）。MCP サーバーは配置し直した。Soro-Lab の `kits/` に `md` は無かった。

- **2026-12-21、その次のセッション: 99 回目の試用（Lab の `trials/r99_20261221`、OneDrive の setup ログの実物）。DESIGN §11.363。消した形は集計の中の `(T where C).列`、意味を変えたのは行の `after`・`before`（同じ時刻の行）**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `76a7b49` まで。利用者（48 度目）:「最終的に、一貫した使いやすい文法を獲得したい。実装コストと既存の .soro ファイルの移行コストは考慮しないでほしい。提案は、取り入れるべきかしっかり吟味して、取り入れるべき内容であれば実装して」。r99 は断り 0、問い 17。
  - **入れたもの**: (1) **前からの不具合: 複数のファイル（と `where`・`sort`）の表で、列・subset の `this`（行そのもの）が別の行を指していた**（`OfAsking` の `AsNamed`）。r99 の probe は 4 行 → 244 行。§11.361 で r98 に勧めた `after this within 1s by 元` もこれで誤っていた。(2) **行の `after ROW`・`before ROW` は、同じ時刻の行のうち同じファイルの行を行の順で後・前に**（§11.299 の見送りを見直した: 「直前の行」が今の文法で書けなかった）。別のファイルの行はどちらでもなく、SR289 はその数だけを言う。`after ROW.時刻` は時刻のまま、`at ROW` は同じ時刻の全部のまま。行ごとの道・`KeptInTime`・`KeptByAsker` は範囲の端の同じ時刻の行だけを足す（`LineAnchor`・`BesideLine`・`Edged`）。(3) **集計の中の `(T where C).列` を断る**（SR111 が `agg(T.列 where C)` を言う。`around (T where C).列` は残る）。(4) **外れた主張の ✗ は文の中では数だけ**（`✗ (5 rows)`、`✗ (3)`）、式と最初の行は SR264 に（`FailingOf`）。(5) **前からの不具合（ランダム編集 640 番）**: SR212 の列の一覧を事実として記録していなかった（`Listed(FactKey.Shown, …)`）。直す前の `76a7b49` でも落ちることを別の作業ツリーで見た。
  - **しなかったもの**（訳は DESIGN）: 次の文の check で SR298 を黙らせる、`level` での取り出し（8 回目）、式の中の `/ 2` を SR268 で。
  - **答えが変わる本**: 複数のファイルの表で `after this`・`before this`・`during this`・`at this` を書いた本（正しくなる）、ログの行の印・`this` の `after`・`before` で同じ時刻の同じファイルの行を数える本。**読めなくなる本**: 集計に `(T where C).列` を書いた本（試用の本。見本には無かった）。期待を直したテスト 12 ファイル。
  - **確かめたこと**: `NinetyNinthTimeTests` 4 件。r99 の本の写しと実物のログ（MCP の `soro-dev`）: probe の 4 つが 244、`before this within 直後 by 元` で r99 の主張 ✓（ページの check 7 つ ✓）。全テスト 2,393 件が Debug と Release で通った。**ランダム編集 636〜641 は 640 番で 12 件が食い違った（上の (5)、前から）。直した後 640 番は 78 件とも一致、642〜647（8 並列、468 回、7 分）は全部一致。次は 648 から**。**見ていないもの**: `ScalingProbeTests`（同じ時刻の端だけを足すので行に比例のはず。静かな窓で `after this` の列を測る）、e2e・VSIX（拡張に触っていない）、`Check-Xlsx`（`after`・`before` は Excel へは値）。
  - Lab の `trials/README.md` に r99 の行を足した（Lab の commit はしていない）。
  - **コミットは `fc89347`**（push していない）。**この版で MCP サーバー（`soro`）を配置し直した**: `/mcp` でつなぎ直すと AI に `this` の直し・同じ時刻の行の順・括弧の断り・✗ の数・新しい手引きが見える。
  - **続けて（利用者:「今回の修正で、処理が遅くなった可能性があるということ？」→ 見込みを説明 →「良い」）**: SR289 の数え方が、表の全部の行の時刻を集計ごとに読み直していた（最初の形）。速い道と同じ時刻の順の索引から同じ時刻の行だけを二分探索で引く形に。全テスト 2,393 件が Debug と Release で通り、**ランダム編集 648〜653（8 並列、468 回、7 分）は全部一致。次は 654 から**。MCP サーバーは配置し直した。**速さはまだ測っていない**: 遅くなりうる残りは、同じ秒の行が多いログの列 `first(T where … after this)`（同じ秒の行の数に比例して場所を比べる）と、`KeptByAsker` で尋ねる行ごとに基準の行を 1 度余分に読むこと。静かな窓で、`76a7b49`（直す前）と今とを交互に、`ScalingProbeTests` に同じ秒の行の多い表の `after this` の列と印の `after` の集計を足して測る。
  - **測った（利用者:「今静かなので測って」、CPU 4〜14%、Release）**: 4 つのファイルが同じ秒に 5 行ずつ書くログ（同じ秒の行が多い）で、本を計算し直す時間。直す前（`76a7b49`）と今（`d098ffc`）を交互に 2 回ずつ、最小値（16,000 行）: 表だけ 24/20 → 26/25 ms（変わらない）、`first(… after this).at` 191/196 → 204/231 ms（+7〜18%）、`count(logs where 元 = this.元 after this within 5s)` 52/49 → 60/58 ms（+約 10 ms）、`any(… before this within 1s by 元)` 8,149/8,394 → 8,411/8,616 ms（+3%）、時刻の `after this.時刻 within 5s` 29/29 → 35/37 ms（ほぼ同じ）、印の `after` の集計 12 個（SR289）50/49 → 43/54 ms（同じ）。4,000 → 16,000 行の伸びは、どれも直す前と同じ形（行に比例）。**直す前からの遅さを見つけた**: `any(logs where … before this within 1s by 元)` は 4,000 行で 0.53 秒、16,000 行で 8.2 秒（15.5 倍: 行 × 行）。直す前の版でも同じ。手引きが r98 から勧めている形そのもの（§11.361）。**次にすること**: この形が速い道（`KeptInTime`・`KeptByAsker`）に乗らない訳を見て、乗せる。測るのに使った本の作り方は、スクラッチの `TiesBenchTests.cs`（同じ秒の行が多い 4 つのファイル、6 つの形）。`ScalingProbeTests` にこの形を足すとよい。
  - **続けて（利用者:「直して」）**: 上の `any(… before this within 1s by 元)` の行 × 行を直した（DESIGN §11.363 の 6、`KeptOfGroup`）。全テスト 2,394 件が Debug と Release で通り、**ランダム編集 654〜659（468 回、8 分）は全部一致。次は 660 から**。静かな窓で測り直した（数は DESIGN §11.363 の「速さ」）: 16,000 行で 14.8 秒 → 0.13 秒。2 の作りの残りの費用は、同じ秒の行が多いログの `元 = this.元 after this` で尋ねる行あたり約 4 µs（行に比例）。**最初の測りのデータは `Z: …` の行が時刻のゾーンと読まれていた**: ログの書き手の名前が `Z` だと同じことが起きる（§11.258 の決まり。直していない、気づき）。
  - **続けて（利用者:「残りの費用を削ってみて」）**: 同じ時刻の行の比べ方を、ファイルの名前と行（`Place`）からファイルの表の行と区画（`LinePlace`）に（DESIGN §11.363 の 7）。機械が静かでなくなったので、同じ版の中で `after this` と `after this.時刻` を交互に測って差を見た: 64,000 行で差が約 +80 → +24 ms ほか、揺れの幅に入った。**速さを測るときの気づき**: 版どうしを比べると、静かな窓が崩れたとき揺れに埋もれる。変えた所だけが違う 2 つの式を同じ版で交互に測ると、揺れが両方に同じく掛かる。
    - 全テスト 2,394 件が Debug で通った。Release は 1 件落ちた（`MadeFilesTests.A_sweep_takes_what_was_not_used_for_a_month_and_what_was_left_half_made`: 単独で 3 回とも通り、今日の全テストの回でも毎回通っていた。作った写しの置き場をほかのテストと共有する揺れと見る。追っていない）。**ランダム編集 660〜665 は 664 番の timeline.soro が 3 通りとも食い違った: 直す前の `76a7b49` でも同じ手順で落ちる、前からのもの（直していない）**。開き直した本だけが「SR215 't_1' is read while the tables are made」を言う（手順 1 `table t_1 from 全体`＋`where … around (全体 where 行 is not empty).時刻, last(全体) within 1h`＋`subset s_2 … around t_1`、手順 15 `全体` の下に `col f_5 = sum(t_1.ファイル by 時刻)`、手順 17 `chart c_6 from s_2`）。再現: `SORO_FUZZ=1 SORO_FUZZ_STEPS=24 SORO_FUZZ_FROM=664 SORO_FUZZ_ONLY=1,8,14,15,17` で `RandomEditTests`。**次は 666 から**。
  - **次の候補**: 新しい試用（r100）で、`before this within 1s by 元` が「直前」として書かれるか、SR289 が別のファイルの行だけで出すぎないか、集計の括弧の断りから `agg(T.列 where C)` に書き直せるか。

- **2026-12-21、その次のセッション: ランダム編集 664 番を直した（DESIGN §11.364）。試用なしの回**。始めに見たこと: 作業ツリーはきれい、CI は緑（`0825898` の push）、未 push は `ceeeb75` までの 22、新しい試用（r100）は無い、Lab の `feedback/open/` は F0018 だけ。
  - **訳**: `around`・`TABLE marked within`・印の注が、時刻の列を `TimeColumn` で直に探していた。`TimeOf` を通らないので「探している間に出会ったものは覚えない」が働かず、探すために読んだ列のセル（まだ作っていない表を読む `f_5`）に SR215 が残った。4 か所とも `TimeOf` を通し、本体は `TimeColumnFound`（`TimeOf` だけが呼ぶ）に名前を変えた。
  - **確かめたこと**: `FiftyThirdTimeTests` に 1 件（直す前の版で落ちるのを見た）。全テスト 2,395 件が Debug と Release で通った。**ランダム編集 664〜669（8 並列、468 回、7.5 分）は全部一致。次は 670 から**。**見ていないもの**: e2e・VSIX・`Check-Xlsx`（触っていない）。MCP サーバーは配置し直していない（答えが変わるのは、時刻の列を探す途中でまだ作っていない表を読む列だけ）。コミットは `347cf8b`。
  - **続けて（利用者:「続けて」）**: ランダム編集 670〜675 は 675 番の schedule.soro "open" だけ食い違った（前から: `holidays` の表に暦を読む表を読む列があると、日付の列を探す間に出会った SR305 が覚えられた）。**DESIGN §11.366**: `HolidayDates` が探す間 `t_findingDates` を立て、§11.364 と同じ守りに。**DESIGN §11.365**: §11.363 の気づき（`10:00:00 Z: started` の `Z` をゾーンと読む）を直した。空白を挟んだ `Z` に `:` が続けばゾーンでない（`UTC:`・`GMT:`・空白なしの `Z` は今までどおり）、`MadeFiles.Version` 8。テストは `FiftiethTimeTests` 1 件・`EditsOfEachKindTests` 1 件 × 3 通り（どちらも直す前の版で落ちた）、`LogReadingTests` の正規表現の期待を直した。全テスト 2,399 件が Debug と Release で通った。**ランダム編集 676〜681（468 回、9 分）は全部一致。次は 682 から**。**見ていないもの**: e2e・VSIX・`Check-Xlsx`（触っていない）。MCP サーバー（`soro`）は配置し直した（`tools/Deploy-Mcp.ps1`）: `/mcp` でつなぎ直すと AI に `Z:` の読み方が見える。
  - **CI の e2e が赤（利用者:「CI が赤くなったので見て」、`347cf8b` までの push の走り `50816478951`）**: e2e のジョブの初めての走りで、「本を開いたときの割り付け」の 1 項目だけが落ちた（テスト 3 つの OS と拡張は緑）。ランナーの VS Code の窓は編集の場所が 714 px で、テストが置いた `size: 0.3` の左の枠が最小幅 220 px に張りつき、本を置いた後 VS Code 自身が左右の幅を入れ替えた（494/220）。Soro の `shapePanes` は形になった枠の大きさに触らない。テストの大きさを 0.4／0.6 にした（どの枠も最小幅に張りつかない）。手元の e2e（`-Build`）は全部通った。**ランナーでは確かめていない**: 次の push の後に `gh run list` で `e2e` を見る。まだ赤なら、窓の大きさ（ランナーの画面は小さい）を `Test-Extension.ps1` で大きくするか、その項目の大きさの比べを、最小幅に張りつかないときだけにする。
  - **ランダム編集を続けて（利用者:「ランダム編集を続けて」）**: 682〜693 は全部一致。694〜699 は 697 番の case-0412.soro "outline" だけ食い違った（前から: `ceeeb75` でも落ちた）。**DESIGN §11.367**: (A) 大きなファイル（輪郭で読む）の「本が名前を出したか」が、取り込んだ本（`use`）の文を見ていなかった → 16 MB を超えるログで、case の本がログの列を名指さないと `{time:datetime}` も文字になり時刻を失っていた（`Workbook.Spoken`）。(B) 表の時刻の列の選び方を、尋ねた単位が記録していなかった → 事実 `FactKey.Times`（`NoteTimes`・`TimesSaid`）。`AsideTimesTests` 4 件（直す前の版で 4 件とも落ちた）。全テスト 2,403 件が Debug と Release で通った。697 番の手順は全部の本で一致、**ランダム編集 700〜705（468 回、6 分）は全部一致。次は 706 から**。**測っていない**: `NoteTimes` は `TimeOf` を呼ぶたびに通る（1 単位 1 表 1 度だけ記録し、2 度目からは `Found` の配列を見るだけ）。静かな窓で `ScalingProbeTests` の `after`・`around` の行を、直す前と交互に。**見ていないもの**: e2e・`Check-Xlsx`（触っていない）。MCP サーバーは配置し直した。
  - **ランダム編集を速く（利用者:「もっと並列にたくさんのテストを回せるようにしたい」、2026-12-22）**: 仕事を早い者勝ちで取る形（`SORO_FUZZ_CLAIMS`、`SORO_FUZZ_SHARD` は消した）、多くの行の本を先頭に、DLL を直に `dotnet test` へ、既定 20 プロセス、メモリのピークと取られた回の数を報告（DESIGN の「並べて回す」の段）。468 回が 5 分 45 秒〜8 分 → 3 分 02 秒。706〜717 を回して全部一致。続けて `-Runs 24` で 718〜741（1,872 回、10 分 07 秒、プロセスは 8 分 58 秒〜9 分 6 秒でそろった、ピーク 19 GB）も全部一致。742〜765 も全部一致したが、全体 13 分 21 秒のうち最初の 4 分は 20 のプロセスの立ち上がりだった: 各プロセスが始まるときに、前の回が残した 10 万ファイル（0.8 GB）を 20 個同時に消そうとしていた（何もしない回で 232 秒）。`TestDirs` の掃除を裏で、錠ファイル `.sweeping` を持つ 1 つだけに（1.6 秒）、ランダム編集の 1 回は `TestDirs.Scope()` の中で作り、通れば消す（落ちた回は残す）。766〜789 は 8 分 46 秒で全部一致、残りは 0.01 GB。
  - **もう一度回して（利用者）**: 790〜813 は 812 番の many rows の 3 通りだけ食い違った（前から）。**DESIGN §11.368**: pair の `by` を消しても、終わりの行・次の始まり・続く間の覚えが前の版のまま（`by` の列を読んだことは記録するが、`by` が無くなったことは残らない）→ 事実 `FactKey.Pair`（`NotePair`・`PairSaid`）。814〜837 は 818 番の schedule.soro "open" だけ食い違った（前から）。**DESIGN §11.369**: 読めない `col` の行に続く SR201・SR205 を `Say` で外していたので、前の版から使い回した単位の所見は外れなかった → 外すのを `Diagnostics` の 1 か所に（`FollowsUnread`）。`EditsOfEachKindTests` に 2 件 × 3 通り（どちらも直す前の版で 3 通りとも落ちた）。全テスト 2,409 件が Debug と Release で通り、812・818 番の手順は全部の本で一致、**838〜861（1,872 回、9 分 45 秒、ピーク 23.6 GB）は全部一致**。MCP サーバーは配置し直した。
  - **続けて（利用者:「続けて」）**: 862〜885 は 866 番の outline.soro "disk"・"outline" だけ食い違った（前から）。**DESIGN §11.370**: SR201 に添える「'原価' is a column of the pivot」（`MadeOf`）は書かれた列を見るのに、記録は作られた列（§11.350 の `FactKey.Columns`）だった → `rows` の無いピボットの下に列を書いても記録が変わらなかった。事実 `FactKey.MadeOf`（`MadeOfSaid`・`NoteMadeOf`）。`EditsOfEachKindTests` に 1 件 × 3 通り（直す前の版で落ちた）。全テスト 2,412 件が Debug と Release で通り、866 番の手順は全部の本で一致、**886〜909（1,872 回、8 分 56 秒）と 910〜933（9 分 12 秒）は全部一致**。MCP サーバーは配置し直した。
  - **もう一度（2026-12-22、試用なし・CI 緑の回）**: 934〜957（1,872 回）は全部一致。**次は 958 から**。ただし全体 13 分 47 秒（20 のうち 3 つのプロセスが 12〜14 分、ほかは約 9 分 50 秒）、**ピークのメモリ 37.4 GB**（前の回は 23.6 GB）。遅かったのは many rows の 937 番（3 通りとも 460〜692 秒、ほかの回は 200 秒まで）。`SORO_FUZZ_TRACE` で 1 通りを見ると、手順 20（`table t_11 from t_9`＋`left join sorted on k = day`、`t_9` は `sorted as p, sorted as q`）が 95 秒で、うち 56 秒がハーネスの全セルの比べ、開き直しの計算は 9.8 秒。同じ日の行が多い列で結合するので行が掛け算で増える（上限 `MaxJoinedRows` 200 万の下）、と読む: 製品の行 × 行ではなく、出来る表が大きいだけ。**`t_11` の行の数は確かめていない**（手順 21 の途中で止めた）。続けて 958〜981（1,872 回、10 分 29 秒、ピーク 16.2 GB）も全部一致。
  - **982〜1005 は 1003 番の many rows "open" だけ食い違った（前から）。DESIGN §11.371**: `where` のあるファイルの表は、読んだ行と残した行の 2 つの索引が同じ表の名前・同じ行で SR210 を言い、同じ行の所見は見つけた順なので、前の版から作ると順が入れ替わった → 最初は「残した行の表は、読んだ表が重複を言っていれば言わない」（`SaidBySource`、`305dc7c`）で直し、1003〜1029（2,106 回、17 分 6 秒、ピーク 17.5 GB）は全部一致した。**その後、取り下げた**: 索引を作る最中に別の索引を作らせる入れ子になり、同じ種類の順の食い違いはほかでも起きうる。**今の直し**: 同じ行の所見は、言った単位の鍵の順に、単位の中は言った順に（`Speakers`）。`EditsOfEachKindTests.A_key_twice_in_a_file_table_with_a_where_is_said_in_one_order` 1 件 × 3 通り（直す前の版で 3 通りとも落ちた）。全テスト 2,415 件が Debug と Release で通った。**今の直しでランダム編集は回していない**。長かったのは many rows の 1017 番（disk 909 秒・outline 640 秒）: 937 番と同じく合成の本の大きな表と見るが、手順は追っていない。MCP サーバーは配置し直していない（同じ行の所見の順だけ）。**1045 番（many rows "disk"・"outline"、手順 15）は前からの食い違い（次のセッションで直した: 下、DESIGN §11.373。以下は直す前の記録）**: 時間で止める手（7・10・15）を含み、通ったり落ちたりする。前の版から作った本は SR210（鍵 `''`）が 1 件多い（SR205 `no column 'kind'` が無いように見えたのは、失敗の文が最初に違う行の前後 5 行しか見せないため: 押し出されただけ）。
    - **調べたこと（2026-12-22）**: 4 回同時に回すと半分ほど落ちる（3 通りを 1 プロセスで。1 通りだけや、記録を重くすると落ちない）。仮説 2 つは外れた: (a) 表を作り直す 3 か所（`InTimeOf`・`Coarse`・`among`）が数で所見を切り落とすこと（言わない形に変えても落ちた）、(b) `Diagnostics` の覚え（数で確かめる: 切っても落ちた）。一時的な記録（`Say`・引き継ぎ・`Unsay`・切り落としを呼び出し元つきでファイルへ）で分かったこと: 前の版から作った本は **`IndexKey { Table = shops }` の単位を 2 度作り、2 度とも SR210 を言う**。1 度目は列のセルを計算する道（`TakeKind → SettledFor → Settled → AllCells → GetCell → ParseData → FindRow → IndexOf → Make`）、2 度目は引き継ぐかを確かめる道（`Kept → Current → CurrentOf → Settle → Stayed → Stayed → Current → CurrentOf → IndexOf → Make`）。開き直した本は 1 度。`IndexOf` は `t.Index` を覚えるので、2 度作るのは、(1) 1 度目を作っている最中に同じ表の `IndexOf` が呼ばれた（入れ子。shops は `col shop : shops` で自分を型にする: `IndexOf` の注の 79 番と同じ種類）か、(2) 同じ鍵の別の `TableData`（型 `shops` が持つ表と、`_keyed` の表が違う）かのどちらか。深い呼び出し元を取る記録にすると時間が変わって落ちなくなり、決められなかった。**次に見ること**: `IndexOf` に「作っている最中」の印を置き、入れ子の呼び出しが来たら記録する（重くない記録で）。(2) なら `ParseData` の `type.Table` と `TableOf(key)` が同じ物かを記録する。
  - **ランダム編集 1030〜1053・1054〜1077（各 1,872 回）は全部一致。次は 1078 から**（§11.371 の今の直しの後。1045 番は両方の回で通った: 時間しだい）。
  - **ランダム編集の大きな表をハッシュで比べる（DESIGN §11.372、利用者:「遅い回を早くできる？」→ 測って →「やってみて」）**: 937 番の手順 20 は、24 万セルから 2,370 万セルの表になり、その全部を文字にする時間（製品の `Format` を含む）が大半だった。100 万セルを越える表は 1 万行ごとの値のハッシュで比べ、食い違ったときだけ全文で見直す。937 番の手順 20 は 38.8 → 18.5 秒（静かな窓、Release）。全テスト 2,415 件が Debug と Release で通った。1054〜1077 は 10 分 19 秒・ピーク 19.6 GB（極端な回が無い組なので、前と変わらない）。**937 番を含む 934〜957 を回し直すと 13 分 47 秒・37.4 GB → 11 分 50 秒・20.2 GB**（937 番の 3 通りは 460〜692 秒 → 351〜552 秒。残りの大半は製品の計算と、3 通りの重い回が最後に残ること）。全部一致。
  - **道具の注意（2026-12-22）**: 長い pwsh の呼び出しの途中で Claude Code が待つのをやめると、「The user doesn't want to proceed with this tool use」と拒否と同じ文面で返るが、PowerShell.MCP では命令が走り続け、結果は次の呼び出しに遅れて届く。拒否と出ても、走ったかを確かめてから答える。ランダム編集は起動（すぐ戻る）と待ちを別の呼び出しにする。
- **2026-12-22、その次のセッション: CI の赤と、ランダム編集 1045 番を直した（DESIGN §11.373）。試用なしの回**。始めに見たこと: 作業ツリーはきれい、CI は `50932989443`（910〜933 の push）が Windows だけ赤、未 push は `f1984b9` までの 10、新しい試用（r100）は無い、Lab の `feedback/open/` は F0018 だけ。
  - **CI の赤**（`63d7658`）: `IncrementalBookTests.What_a_version_given_up_made_to_the_end_is_taken_by_the_next`。止める時間を 2 倍ずつにして最後に止めた版を使うので、何も作り終えていないうちに止まり、次の 2 倍では終わりまで行くと、`made` が空になる（落ち方と作りからの見立て: ランナーで時間は見ていない）。製品の不具合ではない。同じ形の 3 件を `GivenUp`（見つからなければ、その 2 つの時間の間を探す）に寄せた。**ランナーでは確かめていない**: 次の push の後に `gh run list` で見る。
  - **1045 番**（`f62bfdc`）: 上の「次に見ること」の (1) 入れ子だった。訳と直しは DESIGN §11.373。小さな再現は `key shop` の下に `col shop : shops` を足すだけ（時間によらない）。`EditsOfEachKindTests` に 1 件 × 3 通り（直す前の版で 3 通りとも落ちた）。1045 番を 4 つ同時に 3 回: 直す前は 12 回中 5 回落ち、直した後は 0 回。
  - **確かめたこと**: 全テスト 2,418 件が Debug と Release で通った。**ランダム編集 1078〜1101（1,872 回、9 分 35 秒、ピーク 23.0 GB）は全部一致。次は 1102 から**。いま分かっている食い違いは無い。**見ていないもの**: e2e・VSIX・`Check-Xlsx`（触っていない）、速さ（`Kept` で辞書を引く回数が少し増えた。測っていない）。MCP サーバーは配置し直していない（変わるのは、2 度言っていた所見が 1 度になることだけ）。
  - **続けて（利用者:「ランダム編集を回して」、次のセッション）**: 上の 2 つの直しの push の CI（`50987459276`）は緑（Windows も）。**ランダム編集 1102〜1125（1,872 回、9 分 06 秒、ピーク 18.1 GB）と 1126〜1149（1,872 回、8 分 56 秒、ピーク 19.0 GB）は全部一致**。
  - **ランダム編集の種類を増やした（利用者:「続けて」、DESIGN §11.374、`7d351bf`）**: 1078〜1149 で何も出なくなったので、`exclude`・`compare`・`pair`・`fit`・`scenario`・`test`・`solve`・`use` ほかを足した。前からの不具合が 3 つ出て、直した: `exclude` の行を足す・その条件が読む `value` を変えると、読む側が前の値のまま／対にキーと同じ名前の列で本が落ちる。道具の穴も 2 つ直した（どう開いても落ちる本を「一致」と数えていた、乱数の種が偏り 1 度も出ない編集があった）。
    - **確かめたこと**: `EditsOfEachKindTests` に 3 件 × 3 通り、全テスト 2,427 件が Debug と Release で通った。1150〜1173 は（種を替える前に）1162 番だけ食い違い、道具のせいだった。種を替えた後の **1174〜1197（9 分 07 秒、ピーク 20.9 GB）と 1198〜1221（8 分 34 秒、19.7 GB）は全部一致**。種を替えたので、**1173 までの番号は同じ手順を再現しない**。
    - **見ていないもの**: e2e・VSIX・`Check-Xlsx`（書き出しの式も拡張も触っていない）、`exclude` のある大きな表の速さ（条件が読むものが変わると、除く列を作り直す）。**MCP サーバーは配置し直していない**: `tools/Deploy-Mcp.ps1` を回すまで、AI が使う Soro には上の不具合が残る。
    - **気づき（決めていないもの）**: エディタで未保存の CSV を `format` で読む本は、ディスクの文字を読む（保存するまで変更が見えない）。前からの決まり。
    - **まだ無い編集**: 取り込んだ本をエディタで開いて未保存のまま変える道（`OpenBooks`）、zip・xlsx の中のファイル、`mask`・`places`・`subset` の中の `during`。
  - **ランダム編集の種類をさらに増やした（利用者:「続けて」、DESIGN §11.375）**: 上の「まだ無い編集」（zip・xlsx の中のファイル、取り込んだ本の未保存の編集、`mask`・`places`・`subset … during`）と `full join`・名前つきの `mark` を足した。前からの不具合が 1 つ出て、直した（1243 番）: `places`・`sig` を書き足す・変えると、`view`・グラフ・文が引く値が前の桁のまま。
    - **確かめたこと**: `EditsOfEachKindTests` に 1 件 × 3 通り（直す前に落ちた）。直した後の 1222〜1245（9 分 26 秒、ピーク 19.4 GB）と 1246〜1269（9 分 41 秒、17.7 GB）は全部一致。**次は 1270 から**。全テスト 2,430 件が Debug で 2 回、Release で 1 回通った。
    - **道具の誤り**: `Run-RandomEdits.ps1` が「20 のうち 9 失敗」と言ったが、`book: failed moved to …` という編集の行を `: FAILED` と数えていただけだった。大小を区別する。
    - **たまに落ちるテスト（原因は確かめていない）**: Debug の全テストの 1 回で `MadeFilesTests.A_sweep_takes_what_was_not_used_for_a_month_and_what_was_left_half_made` が落ちた。単独では 6 回とも通った。落ちた文は残していない。並んで走る `PackedTests` が `MadeFiles.Forget()` で共有の覚えを消すためと見て、2 つを同じ `[Collection]` にした。その後は落ちていない。また落ちたら、文を残して見直す。
    - **見ていないもの**: e2e・VSIX・`Check-Xlsx`。MCP サーバーはまだ配置し直していない（上と同じ）。
- **2026-12-22、その次のセッション: プレビューの ★（印の行だけ）を直した（利用者の報告、DESIGN §11.376）**。印を書き換えても前の印の行のまま／段組みのピボットで効かない／印の行が無い表が空になる、の 3 つ。
  - **確かめたこと**: テスト 2 件（直す前の版で落ちた）、全テスト 2,432 件が Debug と Release で通った。ランダム編集の比べる中身に、印の行だけの見方を足した。
  - **ランダム編集 1270〜1293（1,872 回、10 分 39 秒、ピーク 21.8 GB）は全部一致。次は 1294 から**。push の CI（`51026128508`）は緑。
  - e2e に ★ の項目が 1 つも無かったので足した（印の変更に付いてくる、段組みでも絞る）。手元の e2e（`-Build`）は全部通った（クリップボードは代わりのもの: 画面がロック中）。
  - **続けて（DESIGN §11.377）**: ★ を押すと選んだ行を見失うのを直した（ページは試験台で見た）。全テスト 2,432 件が Debug と Release で、e2e も全部通った。列のフィルタ（CSV のグリッドも）と、表の上の行の解くリンクも同じ形に直した（全テストと e2e を回し直した）。
  - **見ていないもの**: VS Code の画面を目で、VSIX（利用者が入れ直すまで、入っている拡張は直っていない）。利用者の症状がこの 3 つのどれかは、確かめていない。MCP サーバーは配置し直していない。
  - **次の候補**: 新しい試用（r100）があれば受ける（見る所は §11.363 の回の「次の候補」）。
- **2026-12-22、その次のセッション: 確かめだけの回（製品のコードは触っていない）**。始めに見たこと: 作業ツリーはきれい、CI は緑（`51026128508`）、未 push は `c91b2d3` までの 3、新しい試用（r100）は無い、Lab の `feedback/open/` は F0018 だけ。
  - **MCP サーバーを配置し直した**（`c91b2d3`）: `/mcp` でつなぎ直すと、§11.373〜§11.376 の直し（`exclude`・`places`・★ ほか）が AI にも効く。上の「配置し直していない」はこれで済み。
  - **ランダム編集 1294〜1317（1,872 回、9 分 08 秒、ピーク 19.6 GB）は全部一致。次は 1318 から**。
  - **たまに落ちた `MadeFilesTests.A_sweep_takes_…` の筋道**（コードを読んだだけ。落ちた文が無いので、実際の失敗がこれだったかは確かめられない）: `PackedTests` の `MadeFiles.Forget()` が、`used` を作ってから 2 度目の `Of` までの間に割り込むと、`Used` がアクセス時刻を今に直し、「19 日より前」の確かめが必ず落ちる。`Forget` を呼ぶのはこの 2 クラスだけなので、`[Collection]`（`115af30`）で塞がっている。アクセス時刻が OS やウイルス対策に書き戻される見方は外れ（3,000 件で 0）。
  - **続けて（利用者:「ランダム編集を回して」）**: 1318〜1341（1,872 回、9 分 39 秒、ピーク 21.0 GB）は全部一致。**次は 1342 から**。
  - **プレビューの Excel への書き出し（利用者:「うまく動いていないようだ」、DESIGN §11.378）**: 書き出しの注が 1 列に 1 つで、r99 の本では 273 件・約 48,000 字が 1 つの通知に入っていた → 理由ごとに 1 つ（6 件）、通知は件数と「詳細」。**利用者の症状がこれかは、確かめていない**（聞いた。答えが別の症状なら、そこから見る）。
    - **確かめたこと**: 全テスト 2,433 件が Debug と Release で通った。e2e も全部通った。直す前の書き出しで `Check-Xlsx` は見本 25 冊が全部一致・修復なし、r99 の本も修復なし（式の書き方は、この直しで変えていない）。
    - **見ていないもの**: VS Code の通知と「詳細」のボタンを画面で。VSIX は利用者が入れ直すまで前のまま。
  - **たまに落ちるテスト**: Release の全テストの 1 回目（e2e と並べて走らせた）で `IncrementalBookTests.The_blocks_a_column_given_up_halfway_worked_out_are_taken_by_the_next` が 1079 行（`no block taken`）で落ちた。答えの正しさ（1077 行）は通っている。8 つ同時に 3 回（24 回）と、単独の Release の全テストでは落ちず、原因は確かめていない。止めた時間しだいで、使い回せる塊が無い版に当たったかと見る（`GivenUp` の `enough` は塊が 1 つあれば足りるとするが、次の版が受け取れるかは見ていない）。
  - **続けて（利用者:「ランダム編集を回して」「プッシュして」）**: 利用者の指示でこちらから push した（`3092446..423c935`）。CI（`51062154562`）は赤だが、コードのせいではない: macOS のランナーが混雑で割り当てられず、そのジョブは始まっていない。Windows・Ubuntu・拡張・e2e は緑（§11.373 の `GivenUp` の直しも Windows で通った）。**次の push で macOS を見る**。
    - **1342〜1365 は 1350 番の incident.soro だけ 3 通りとも落ちた（前から）。DESIGN §11.379**: 元が複数の表を `full join` すると、相手だけから来た行で、`count(T.元.列)` は例外（本が開けない）、列 `元.列` は SR201。どちらも空に（`PartOf`）。`EditsOfEachKindTests` に 1 件 × 3 通り（直す前の版でどれも落ちた）。
    - **確かめたこと**: 全テスト 2,436 件が Debug と Release で通った。直した後の **1342〜1365（1,872 回、8 分 40 秒、ピーク 18.3 GB）は全部一致。次は 1366 から**。MCP サーバーは配置し直した。
    - **見ていないもの**: e2e・`Check-Xlsx`（拡張も書き出しの式も触っていない）。
    - **利用者の返事**: Excel への書き出し（§11.378）の動作は、後で利用者が確認する。
    - **気づき（決めていないもの）**: `count(T.相手.列)`（`join` した表の名前を通した列を、表の外から）は SR201 で断り、勧めは別の列名。同じ形が元の名前なら読める（`T.元.列`）。
  - **その次のセッション（2026-12-22）: 外からのコードレビュー（`423c935`、Lab の `reviews/20261222-423c935/`）を済ませた。DESIGN §11.380**: 優先の 4 つと次点の大半を直した。直していないものと訳は §11.380 の終わりと status.md。レビューに無い不具合も 2 つ直した（ピボットの列の集計に時刻と `by` を併せると表の全部の行を数えた、行を指す列を `by` にした対の `終了.id`）。
    - **確かめたこと**: 全テスト 2,451 件が Debug と Release で通った。ランダム編集 **1366〜1389（1,872 回、10 分 13 秒、ピーク 19.6 GB）は全部一致。次は 1390 から**。e2e 全部、`npm run unit` 16 件も通った。段組みのピボットで次の印に着くこと（閉じた組も）は試験台をブラウザで見た（サーバーの答えは試験台が作った）。
    - **続けて `Check-Xlsx`**: 見本 25 冊は全部一致。§11.380 の本で 1 つ見つけて直した（`by` の列に空のセルと `""` の両方があると、書き出した式の答えが違った。値で書いて注に言う）。直した後の全テスト 2,453 件が Debug と Release で通った（e2e とランダム編集はこの直しの前のもの）。
    - ~~次に直すもの~~（次のセッションで直した: 下、§11.381）: Excel への書き出しで、大文字と小文字だけが違う文字を Excel が同じとし、黙って違う答えになる。再現: `組` が `a`・`A`・`b` の表の `count(t by 組)`、`if(組 = "a", 1, 0)`、`rank(by 組 sort id)`。案と、ほかの場所は §11.380 の「直していないもの」。
    - **見ていないもの**: Linux のパス（`Data.csv` と `data.csv`）とファイルのモードは CI の Linux で初めて走る。`release.yml` の `sums` は次のタグで初めて走る。空でない roots を返す実物のクライアントでの書き込み。
    - MCP サーバーは配置し直した（動いているものは繋ぎ直すまで前のまま）。VSIX は利用者が入れ直すまで前のまま。
  - **次の候補**: 上と同じ（r100 があれば受ける）。
- **2026-12-22、その次のセッション: Excel への書き出しで、本と Excel の「同じ」が違うところを直した（DESIGN §11.381）。試用なしの回**。始めに見たこと: 作業ツリーはきれい、CI の赤（`51062154562`）は macOS のランナーが割り当てられなかった分だけ、未 push は `2de7a38` までの 3、新しい試用（r100）は無い、Lab の `feedback/open/` は F0018 だけ。
  - 上の「次に直すもの」（大文字と小文字）は済み。実物の Excel で試すと、もっと当たりやすいものが出て、合わせて直した: 空のセルが 0・false と同じになる、数・日付をキーにした表を指す列が `#N/A`、`count(t where 品.単価 > 15)` が 1 つの単価で全部の行を数える。
  - **確かめたこと**: 全テスト 2,464 件が Debug と Release で通った。`Check-Xlsx` は見本 25 冊が全部一致。3 冊の試しの本は、本が誤りと言う 4 個だけが違う（注が言う）。
  - **`Check-Xlsx` が今まで見落としていたもの**: 文字を大小を問わずに比べていた（直した）。見本には、空のセル・数のキー・大小だけ違う文字を式が読む所が無い: 見本が一致しても、この種の誤りは見えない。書き出しの式を触ったら、`ExportTests` の 5 つの本のような、空と取り違えのある本でも回す。
  - **見ていないもの**: e2e・VSIX・ランダム編集（拡張も増分の作りも触っていない。**次は 1390 から**のまま）。
  - **速さを測った（利用者:「今静かなので測って」）**: 最初の形は列の多い表を写す本で 8.8 → 14.2 秒に遅くなっていた → 式を逃がすのを列に 1 度にして、直す前と同じか速い（数は DESIGN §11.381 の「速さ」）。その本のファイルは 47 → 87 MB に大きくなった（式が長い分）。
  - **次の候補**: 上と同じ（r100 があれば受ける）。
- **2026-12-23: 1.5 GB の CSV で Ctrl+↓ が末尾へ行かないのを直した（DESIGN §11.382、利用者の指摘）**。順に読んで 8 秒かかっていたのを、並列で 0.4 秒に。読み終える前に押したときは、読み終わってから末尾へ行く。
  - 続けて（利用者:「ctrl+end も直して」）: 読み終える前の Ctrl+End も、読み終わると末尾へ行く。合わせて、読み終わったときに見ている行が別の所へ飛ぶのを直した。
  - 続けて（利用者:「さらに下を押すとグリッドが真っ黒」）: 末尾を行き過ぎて行が全部消えるのを直した（DESIGN §11.383）。再現したのはホイールで、↓ のキーだけでは出なかった。**利用者の環境で消えたかを聞く**。
  - 続けて（利用者: 新規行へ動く枠が下へ行き過ぎて戻る）: 詰めて並べた表で、枠が置き直された行に付いていくようにした（DESIGN §11.384）。
  - 続けて（利用者:「ctrl+上下の処理が、少し遅くなることがある」）: 全部の列の空のセルを、読み終えた時に 1 度だけ調べておくようにした（DESIGN §11.385）。
  - 続けて（利用者:「ctrl+home/end で、セルフォーカスの枠が消えてしまう」）: セルを選んでいないときと、枠が滑っている途中を直した（DESIGN §11.386）。セルを選んである普通の状態では再現していない。**利用者の環境で消えたかを聞く**。
  - 続けて（利用者:「ctrl+pgdn を押すと、そのあとキー操作でセルを移動できなくなる」）: 表の外（ページの body）にあるキーも表が受け取るようにし、Ctrl+PageUp・PageDown は VS Code のタブ切り替えだけに譲った（DESIGN §11.387）。
  - 続けて（利用者:「スクロールバーで動かしているとき、一瞬各セルが空っぽになってちらつく」）: 行を窓に留まる層（`#pane`）に描き、届いていない行は直前の行で待つようにした（DESIGN §11.388）。
  - 続けて（利用者:「その不具合を直して」）: セルに入力中にスクロールしても、入力の箱が閉じないようにした（DESIGN §11.389）。
  - 画面に**本当に出た絵**は、CDP の `Page.startScreencast` で録る。ページの中から DOM を見ただけでは、ブラウザが先に出すスクロールの空きは見えない（§11.388 はそれで 1 度直しそこねた）。
  - 実物の画面を見る手: 別プロファイルの VS Code を `--extensionDevelopmentPath`・`--remote-debugging-port` で起こし、`/json` の `iframe`（webview）に CDP でつないで `#view` のある実行環境を探す。キーもホイールも送れ、絵も撮れる。`*.csv` は `workbench.editorAssociations` で `soro.sheet` に結び付ける。
  - **見ていないもの**: 利用者の VS Code での実物（VSIX を入れ直すまで前のまま）。ランダム編集（増分の作りは触っていない。**次は 1390 から**のまま）。
  - `test/grid-harness.html` は Ctrl+↑/↓ に答えるようになった（`?rows=15985522`。読んでいる間は `&head=42726&read=5000`）。headless の Edge の `--virtual-time-budget` では、動いた後の行が描かれない: 実時間で撮る。
- **2026-12-23、次のセッション: r100 を受けた（DESIGN §11.390）**。`soro_query` が問いの `where` の `this` を断っていた不具合を直し、`check NAME 式`（ラベル無し）、SR270 の例外（名前で引いた check の長さ）、外れた主張が行を出す問いを言うこと、「Between files」の文、`edits` の `old` を省けること、手引きと下書きの一言を入れた。`by` を印の行と読むのは見送り（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,493 件が Release と、Debug の 2 回目で通った（1 回目は下の 1 件）。ランダム編集 1390〜1395 は 468 回すべて一致（**次は 1396 から**）。実物のログ 45 本で、CLI と MCP（Debug）の両方。CI は `51114993064`（§11.389 まで）が成功。
  - **たまに落ちるテスト**: Debug の全テストの 1 回目で `LspTests.A_cell_typed_in_a_filtered_preview_goes_to_its_row_after_the_book_filtered_it_away` が落ちた。**直した（DESIGN §11.391）: テストの揺れではなく、本物の不具合**。プレビューを作るスレッドと、行を答えるスレッドが、同じ本の鍵の無い覚え書き（`RowStates`）を同時に書いていた。同じ種類の漏れを Core で洗い、`TableData` の列の索引も直した。
  - **たまにしか落ちない LSP のテストの再現のしかた**: 別プロセスで 160 回並べても出ない（毎回コードが温まる前）。1 つのプロセスの中で、テストの本体を `Parallel.ForEachAsync` で 16 並列・数千回呼ぶと 10 秒ほどで出る。サーバー側のスタックは `RemoteInvocationException.DeserializedErrorData`（`CommonErrorData.StackTrace`）にある。
  - **見ていないもの**: e2e と VSIX（拡張側の変更は LSP の補完の 1 か所だけで、テストは足していない）。
  - **次の候補**: 試用なら、`check NAME 式` と外れた主張の問いが使われるかを見る。
- **2026-12-23、次のセッション: c02 を受けた（DESIGN §11.392）**。`during ROW to next` をどの表の行にも、空の時刻で数えるのは SR306（**答えが変わる**）、`lines` を JSON の行に、1 つのオブジェクトの `.json` を値ごとの行に、SR259 から別の表が読む行を除く、SR227 に列の名、行番号だけが動いた所見を新しいと言わない、手引きの `write:all` を消した。見送った提案は無い（`accept` は c02 も求めていない）。
  - **確かめたこと**: 全テスト 2,503 件が Debug と Release の両方で通った。ランダム編集 1396〜1401 は 468 回すべて一致（**次は 1402 から**）。c02 の再現の本 4 つが、指摘のとおりの答えになった。
  - **見ていないもの**: e2e と VSIX（拡張側は LSP の補完の説明 1 つだけ）。実物のログ（c02 の本と顧客のログは置いていない）: 合成の再現 4 つだけ。速さは測っていない（`to next` は表ごとに次の行を 1 度求めて残す。SR259 の数え直しは、当てはまるファイルを 1 度読み直す）。
  - **次の候補**: `tasks` を丸ごと読む手引きも 83 KB で 1 回の答えに収まらない（`write:all` と同じ）。`tasks` は常に守ることと名前の一覧だけにする案。試用なら、SR306 が出すぎないか、`to next` が再起動ごとの区切りに使われるかを見る。
- **2026-12-23、次のセッション: r101 を受けた（DESIGN §11.393）**。文の中の表 SR311、`{{ 21 }}` を手で打った数と数える、日の間隔と「おき」SR312、`filename` の数を桁区切りなしで、overview のそろった沈黙を 1 行に、手引きの check の最初の例。見送り: `by 元` を印の行と読む（または `by 元 of 印`）、`subset … marked`（理由は DESIGN の表）。ついでに、Excel への書き出しが 0 行の表の空の行を数える誤りと、1 行の表の `countDistinct(… where …)` が `#VALUE!` になる誤りを直した（r101 の本を `tools/Check-Xlsx.ps1` に掛けて見つけた）。
  - **確かめたこと**: 全テスト 2,527 件が Debug と Release の両方で通った。ランダム編集 1402〜1407 は 468 回すべて一致（**次は 1408 から**。書き出しと手引きの直しはその後）。`Check-Xlsx.ps1` は r101 の本と見本の全部で食い違い 0。r101 の本の写しと実物のログ 45 本で、入れた所見が出ること、直した文では出ないことを見た。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。MCP サーバーは配置し直していない（AI には古い手引きと所見が見える）。
  - CI の `51186929687`（§11.391）の赤は、macOS のランナーが割り当てられなかった分だけ。ほかの 4 つは成功。
  - **次の候補**: `tasks` を丸ごと読む手引きが 1 回の答えに収まらない件（上の c02 の項）。試用なら、SR311 が出すぎないか、label を文にする形が手引きから書かれるかを見る。手引き `tasks:logs2`（上限 36,000 字）と `write`（64,000 字）は上限のすぐ下: 足す前に何かを縮める。
- **2026-12-23、次のセッション: r102 を受けた（DESIGN §11.394）**。問いの外れた `all(…)`・`count(…) = 0` が行と問いを言う、場所でない文字の誤りが書き方と近いファイルを言う、overview の対に `col 普段`。試すうちに見つけて直したもの: 16 進の 2 つの綴りの比べは SR303（**答えが変わる**: 黙って 0 行か全行だった）、subset・絞った表・複数の元の表の行は元の表の行と `=` で比べられる、式の `at` も `"FILE:LINE"` を取り、問いの `稼働 at "FILE:LINE"` はピボットと対ではその表の行。見送り: `at "FILE"`、`over bursts`、`by` を印の行と読む（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,542 件が Debug と Release の両方で通った。ランダム編集 1408〜1413 は 468 回すべて一致（**次は 1414 から**）。実物のログ 45 本で、r102 の本の写しに CLI で尋ねて見た。`Check-Xlsx.ps1` は、行と行を比べる試しの本、r102 の本の写し、見本の全部で食い違い 0。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。速さは測っていない（文字の比べに、綴りが違うときの `0x` の確かめが 1 つ増えた）。MCP サーバーは配置し直していない（AI には古い手引きが見える）。
  - Lab の `trials/README.md` に r102 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、`普段` が沈黙の読み違いを止めるか、SR303（16 進）が出すぎないかを見る。手引き `tasks:logs2` と `write` は今も上限のすぐ下。
- **2026-12-23、次のセッション: r103 を受けた（DESIGN §11.395）**。提案を試して見つけた不具合を直した: `find` の `{重さ:level}` と `{…:datetime FORMAT}` は読んだ文字のままで、`重さ >= "Warn"` が黙って 0 行だった（**答えが変わる**）。`0x…` と書いた数との比べは、相手を 16 進として読む（`コード = 0x80070005`。`hex(…)` は並べ替えと計算用に残る。10 進の `hr != 0` は今も SR303）。下書きに、重さの印の後ろのコードを読む `find` の行。overview に Warn 以上の行の種類。proposeBook の答えの subset は件数と最初の行だけ。SR283 は `X is not empty` だけの条件を数えない。ページの `_` は要るところだけ `\_`。見送り: `by` を印の行と読む、`?` の別の印、`.odl` の種類を言う（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,562 件が Debug と Release の両方で通った（その後に変えたのは soro_proposeBook の `rows` の説明の一句だけ）。ランダム編集 1414〜1419 は 468 回すべて一致（**次は 1420 から**）。`Check-Xlsx.ps1` は r103 の本の写しと見本の全部で食い違い 0。16 進の試しの本では 2 つ違うが、空のセルとの大小の比べで、書き出しが前から注で言う形。実物のログ 45 本で、r103 の本の写しと、重さとコードを 1 行の `find` で読む形の両方を CLI で見た。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。速さは測っていない。MCP サーバーは配置し直していない（AI には古い手引きが見える）。
  - Lab の `trials/README.md` に r103 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、`コード = 0x…` が手引きから書かれるか、下書きの `find` の行がそのまま残るかを見る。`!=` は空のセルも数えるので、`hr != 0x0` が読み違えられないかも。手引き `write` は 64,000 字のすぐ下（足す前に何かを縮める）。
- **2026-12-23、次のセッション: r104 を受けた（DESIGN §11.396）**。`!=`・`not in`・`not has` が取る行の半分より多くが空のセルなら SR313（`find`・`match` が読む列だけ。意味は変えない。本の所見と、問いの答えの前）。**`value NAME = ROW` は行に名前を付けて ★ を付けない**（§11.276 の「`value` は行を持たない」を取り消した）。SR283 は条件の一部が subset の条件のときも言う。overview は、リズムでない沈黙を先に、id で束なる行を `find` とピボットで言う。`tasks` に残っていた、断られる文法 4 か所（`mark X = 表 where …`、`end next`）を直し、テストで見張る。見送り: `!=` を SQL の NULL のように読む、`from … except …`、`let`、読まれないファイルの数（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,579 件は Debug と Release の両方で、補完のテスト 1 件（断られる `mark m = items where ` を補完させていた）だけが落ちた。テストを直して、その組と手引きの組が両方で通った（全体は走らせ直していない）。ランダム編集 1420〜1425 は 468 回すべて一致（**次は 1426 から**。合成の本に、行の `value` と、空のセルを取る `!=` の塊を足した）。`Check-Xlsx.ps1` は r104 の本の写しと見本の全部で食い違い 0。実物のログ 45 本で、所見・overview・案内どおりのピボットを CLI で見た。
  - **見ていないもの**: e2e と VSIX（プレビューで名前つきのブックマークを外すと `value` に変わるのは、GridEditor のテストだけで見た）。速さは測っていない（SR313 は当たりうる条件ごとに 2 回数える。前の版と同じなら数え直さない）。MCP サーバーは配置し直していない（AI には古い手引きが見える）。
  - Lab の `trials/README.md` に r104 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、SR313 が出すぎないか、`value` と `mark` が行に書き分けられるか、overview の id の案内からピボットが書かれるかを見る。手引き `write` は今も 64,000 字のすぐ下。
- **2026-12-23、次のセッション: r105 を受けた（DESIGN §11.397）**。**`by 元, wc of ROW`** は名指した行と同じ 元・wc の行（読むときに `元 = ROW.元 and …` へ開く。10 回あまり断ってきた判断を取り消した。`by` だけなら前と同じく問う行）。`by` の鍵が問う行で空なら SR314（`find`・`match` が読む列だけ。条件の中だけ。本の所見と、問いの答えの前）。`prev(logs.内容 by 元)` は logs の subset の行の上でも logs に沿う。`show "… {} …"`。`shape()` の数字は `<n>`（**答えが変わる**: 形を `9` と比べる本）。行を始めない場所の SR310 は上の行を言う。見送り: 空の鍵を条件から外す、info の「確かめた」印（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,606 件が Debug と Release の両方で通った。ランダム編集 1426〜1431 は 468 回すべて一致（**次は 1432 から**。合成の本に `by … of`、subset の行の上の窓、空の鍵の塊を足した）。`Check-Xlsx.ps1` は、`by … of` の試しの本、r105 の本の写し、見本の全部で食い違い 0。伸び方の試し（4,000 行と 16,000 行）は、足した 2 つの形とも 3.1〜3.6 倍で、行の数なり。実物のログ 45 本で、r105 の本を新しい形に書き直した写しを CLI で見た。Lab と見本の本 162 冊で SR314 は 0 件（わざと空の鍵で問う subset を足した r105 の写しでは出る）。
  - **見ていないもの**: e2e と VSIX（言語サーバーの補完に `of` の説明を足しただけ）。CI（§11.391 より後のコミット）。MCP サーバーは配置し直していない（AI には古い手引きが見える）。
  - Lab の `trials/README.md` に r105 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、`by … of 印` が手引きから書かれるか、SR314 が出すぎないか、`show` の `{}` が使われるかを見る。手引き `write` は今も 64,000 字のすぐ下（足す前に何かを縮める）。
- **2026-12-23、次のセッション: r106 を受けた（DESIGN §11.398）**。16 進のコードを引用符で比べるのは断る（`hr = "0x00000000"` → `hr = 0x00000000`。鍵 `内訳["0x…"]` と `has "0x…"` は文字のまま）。`has ""`・`starts ""` などは断る。`first(… after 印)` が印と別のファイルの行なら、問いの答えでも言う（直し方は `after 印 by 元 of 印`）。下書きが `hr=0x…` を読む `find` の行を書く。SR268 の文に章の数の言い方。見送り: `after 印 same 元`、`files(logs)`、断りの文から前の本の行数と時刻を除く、`.odl` の種類（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,632 件が Debug と Release の両方で通った。ランダム編集 1432〜1437 は 468 回すべて一致（**次は 1438 から**、r107 で済み。合成の本に、16 進の `value` との比べは足していない）。`Check-Xlsx.ps1` は r106 の本の写しと見本の全部で食い違い 0。実物のログ 45 本で、下書きが `hr` を読むこと（`hr=0` と `hr=0x00000000` が混ざるログ）、別ファイルの文、断りの文を CLI で見た。
  - **見ていないもの**: e2e と VSIX（言語サーバーの補完を 1 か所変えた）。速さは測っていない（問いの答えの後に、`first(… after 印)` をもう一度尋ねる）。MCP サーバーは配置し直していない（AI には古い手引きが見える）。
  - CI の `51186929687` の赤は macOS のランナーの分だけ（r101 の項）。§11.392 から後のコミットは push されていないので、CI は通っていない。
  - Lab の `trials/README.md` に r106 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、引用符つきの 16 進で断られた後に 1 度で直せるか、下書きの `hr` の行が残るか、別ファイルの文を読んで `by 元 of 印` に直すかを見る。
- **2026-12-23、次のセッション: r107 を受けた（DESIGN §11.399）**。**集計の中の群の問い** `only(T show count() by 元)`・`count(T show n = count() by K having n > 2)`・`largest(…, n)`（隠れたピボットになる。`GroupsAsked`、`Workbook.EveryTable`。`Workbook.Tables` には出ない）。問いは **式の並びの最後に表の問いを 1 つ**置ける。群の問いの `show` の中で `by 元`・`this.元` が使える。`gap` の対の行がその書き手の普段の長さなら、答えの横で言う。別ファイルの注の直し方は `after last(X) by 元 of last(X)`（名前を付けさせない）。**見つけた誤りも直した**: `where`・`sort`・`top` のあるファイルの表（と時刻の順に並べた表）の計算列の誤りが、どこにも出ていなかった。見送り: `ordinal(…)`、`brief 列`、`rhythm` の列、`over usual` の変更、`.otc`（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,670 件が Release で通った（Debug は、手引きの字数の 1 件を縮める前の走りで 2,669 件、その後に関係する 53 件）。ランダム編集 1438〜1443 は 468 回すべて一致（**次は 1444 から**。合成の本に、群の問いの塊を足した）。伸び方の試しに 1 行足した。`Check-Xlsx.ps1` は、群の問いの試しの本、r107 の本の写し 2 冊、見本の全部で食い違い 0。Lab と見本の 164 冊を前の版と比べ、違いは SR268 の文と、前は黙っていた誤りだけ（r74・r89・r90・r99・r100・r102・r103）。
  - **見ていないもの**: e2e と VSIX（補完に `show` の語を足した）。速さは測っていない（沈黙の注は、引用ごとにもう一度尋ねる）。MCP サーバーは配置し直していない（AI には古い手引きが見える）。CI は §11.392 から後のコミットが push されていないので通っていない。
  - Lab の `trials/README.md` に r107 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、「それぞれ N 回」が `only(T show count() by 元)` で書かれるか、式の後の表の問いが使われるか、沈黙の注が出すぎないか、`where`・`sort` のある表の誤りが下書きから出ないかを見る。
- **2026-12-23、次のセッション: r108 を受けた（DESIGN §11.400）**。**鍵が 2 つ以上なら `by (元, wc) of ROW`** と括弧を要る形にした（括弧なしは断り、書く形を言う。鍵 1 つは `by 元 of ROW` のまま）。`first(… after last(X) by 元 of last(X))` の X が 2 つ以上の 元 にまたがるなら、答えの横で言い、それぞれの最後を出す式を書く（`OneOfSeveral`、所見ではない）。群の問いの `show` の `prev`・`next` は、`by` を外した行の問いを書いて断る。SR268 の文は、書かれた数の種類のことだけを言う（`OfItsKind`）。**手引きの誤りを直した**: 引き継ぐ値は `版 ?? last(版 before this by 元)`（`before this.時刻` は同じ時刻の下の行を空にし、実物で 158 行）。見送り: `is not 0x0`、`after ROW same K`、`block` で新しいページを足すこと（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,685 件は、Release では手引き `write` の字数の 1 件だけが落ち（ちょうど 64,000 字）、縮めてその組が通った。Debug では全部通った。ランダム編集 1444〜1449 は 468 回すべて一致（**次は 1450 から**）。`Check-Xlsx.ps1` は r108 の本の写しと小さな試しの本で食い違い 0（見本の全部は回していない: 書き出しは触っていない）。実物のログ 45 本で、r108 の本の写しの主張 6 つが成り立つ。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。速さは測っていない（`OneOfSeveral` は印と値ごとに `countDistinct` を鍵の数だけ尋ねる）。MCP サーバーは配置し直していない（AI には古い手引きが見え、括弧なしの形を書く）。CI は §11.392 から後のコミットが push されていないので通っていない。
  - Lab の `trials/README.md` に r108 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - 続けて（利用者の指摘）: Ctrl+クリックで定義へ行けない語を、見本・Lab・利用者の本の全語で調べて直した（`Server.NameAt`、§11.401）。VSIX は作り直していない（画面では見ていない）。
  - 続けて: 名前の判定を Core の `Names`（`Soro.Core/Names.cs`）に移し、Ctrl+クリック・列の名前の変更・列の削除が同じ判定を使う（§11.402）。見本の全部の列を変えて読み直すテストを足した。
  - r108 の次の候補だったもの: 試用なら、`by (元, wc) of` が 1 度で書かれるか、`OneOfSeveral` の注を読んで `max(… show …)` に直すか、注が出すぎないかを見る。手引き `write` と `tasks:logs2` は、どちらも上限のすぐ下（足す前に何かを縮める）。
- **2026-12-23、次のセッション: r109 を受けた（DESIGN §11.403）**。文法は変えていない。`only(X) = min(X)` は SR275（問いの答えでも言う）。外れた `all(T, any(U … before this within 1s))` は、同じ時刻の下の行で当たるなら `around this before 1s` を言う（`AtTheirVeryTime`）。条件か `top N` で終わった問いの後の、表の問いや式は、そうと言って断る（`Ended`）。**SR315（情報）**: 種類を名前で 2 つ以上除いた subset が、もう 1 つを生の条件で除いている（`Workbook.Leftover.cs`）。見送り: 断りが別のフォルダを勧める、`.odl` の数、`find` の `}?` の所見（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,740 件が Debug と Release の両方で通った。ランダム編集 1450〜1455 は 468 回すべて一致（**次は 1456 から**）。`Check-Xlsx.ps1` は r109 の本の写しで食い違い 0（見本の全部は回していない: 書き出しは触っていない）。実物のログ 45 本で、提案の場面の問いを CLI で尋ねた。Lab と見本の 162 冊で、SR315 は r109 の 1 件だけ。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。速さは測っていない（外れた `all` だけ、条件を書き換えて 1〜2 回数え直す）。MCP サーバーは配置し直していない（AI には古い手引きと所見が見える）。CI は §11.392 から後のコミットが push されていないので通っていない。
  - Lab の `trials/README.md` に r109 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、`around this before 1s` の案内で `context` を見に行かずに直せるか、SR315 が出すぎないかを見る。
- **2026-12-23、次のセッション: r110 を受けた（DESIGN §11.404）**。文法は変えていない。**どの行が尋ねても同じ条件は 1 度だけ求める**（`OfItsRows`・`SameForEveryRow` が `時刻.date`・`印.時刻`・別の表の行と集計を読める。32 秒の問いが、読み込みを除いて 0.1 秒未満に）。**`count(where 量 != sum(上限.数))` が断られていた**のを直した: 集計がどの表のことかの読み方が 3 か所（計算、名前の確かめ、Excel の式）に写してあり、§11.293 の直しが 1 か所にしか入っていなかった。`TableNamedIn` の 1 つにした。`（残り 0 行）✓` の空白、下書きの pid と tid の注、手引き（既知のエラーを表の行で持つ形、`in` に 16 進、`find` の `?`）。見送り: `explain`・`unexplained(…)`、`after X by 元` と `prev(… by 元)` の既定、ログの行の `above`（理由は DESIGN の表）。
  - **ランダム編集 1459 で、前からの食い違いを見つけて直した**: 時刻の列を探す間に足した `cumsum` の途中の和（`CumsumRows`）が、その間だけの誤り「depends on itself」を残していた。`Remember` には前から守りがあり（§11.277）、`cumsum` だけ別の持ち方で漏れていた。探している間に覚えた答えを読み直した側のセルも残さない（`Recall`）。
  - **確かめたこと**: 全テスト 2,752 件が Debug と Release の両方で通った。ランダム編集は、直した後の 1456〜1467 が 936 回、最後の形の 1468〜1473 が 468 回、すべて一致（**次は 1474 から**。合成の本に、どの行が尋ねても同じ条件の塊を足した）。伸び方の試しに 5 行足した（2〜4 倍）。見本と Lab の 167 冊を前の版と比べ、違いは ✓ の前の空白と、書かれ続けている Steam のログの行の数だけ。`Check-Xlsx.ps1` は見本の全部、r110 の本の写し、既知のエラーの表を足した本、試しの本で食い違い 0。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。MCP サーバーは配置し直していない（AI には古い手引きが見える）。CI は §11.392 から後のコミットが push されていないので通っていない。
  - **道具の注意**: `Check-Xlsx.ps1` は Debug の CLI を使う。Release だけを作り直すと古い書き出しを見る。
  - Lab の `trials/README.md` に r110 の行を足した（commit はしていない。r101 の行はまだ無い）。
  - **次の候補**: 試用なら、既知のエラーの表が手引きから書かれるか（`explain` がまた求められるか）を見る。手引き `tasks:logs`・`tasks:logs2`（36,000 字）と `write` は上限のすぐ下。
- **2026-12-23、次のセッション: r111 を受けた（DESIGN §11.405）**。**文法を変えた**: 閉じる印（`}`・`]`・`)`）の直後の文字の `?` は `\?` と書く（`find 内容 "Client/{版}\?"`）。そこでの `?` は「無くてもよい」の印だけで、印として読めなければ断る（`PatternRows.FromFormat`・`Lettered`・`Written`）。群の問いをピボットと同じに読む: 鍵に `every`（`by 日 = 時刻.date every day`。計算は隠れたピボット、`Workbook.StepsAsked`）、`show` の名前どうしの参照、問いの中の `largest(T show …, 式)`。書き手ごとの回復は `largest(失敗 show r = … by 元, r.時刻).r` で行として返る（注と手引きの勧めもこの形）。SR298 に毎日・毎週など、SR287 は同じ行の写しも言う。見送り: `recovery(…)`、check の数、SR268 の「つ」、ページの `let`、`.otc`（理由は DESIGN の表）。
  - **前からの不具合を見つけて直した**: ピボットの `sort r.時刻`（行を持つ列の、その行の列）が黙って無視され、鍵の順で並んでいた。`X.Y` をいつも結合の列の名前と読んでいたため。`SortColumns` が、X という結合も表も無ければ式にする。ピボットの `sort` に無い名前も SR205 で言う（`across` のあるピボットでは警告）。見出しが `http.status` のファイルの列は、式でもその名前で読める（`NamedInTwo`）。
  - **確かめたこと**: 全テスト 2,779 件が Debug と Release の両方で通った。ランダム編集 1474〜1485 は 936 回すべて一致（**次は 1486 から**。合成の本に、`sort 行.列` のピボットと `every` の問いを足した）。伸び方の試しに 2 行足した（行が 4 倍で 3.0 倍と 2.1 倍）。見本と Lab の 168 冊を前の版と比べ、違いは `}?` を書いた Lab の本、足した所見、書かれ続けている Steam のログだけ。`}?` で断られる Lab の本 14 冊は、`\?` に直した写しで前の版と答えが同じ（Lab の本は記録なので直していない）。`Check-Xlsx.ps1` は見本の全部、r111 の本の写し、新しい形の試しの本で食い違い 0。
  - **見ていないもの**: e2e と VSIX（拡張の TypeScript は触っていない。`Soro.Lsp` は、グリッドの並びを本に書く時に式の `sort` を `sort: 式` と書いていたのを直した。`LspTests` に足した）。問いの中の `every` は補完に出ない。MCP サーバーは配置し直していない: **それまで、AI には古い手引き（`{版}?` が文字）が見える**。CI は §11.392 から後のコミットが push されていないので通っていない。
  - Lab の `trials/README.md` に r111 の行を足した（commit はしていない）。
  - **次の候補**: `Deploy-Mcp.ps1` の後の試用で、`\?` が一度で書かれるか、`every day` の主張が手引きから書かれるかを見る。
- **2026-12-23、同じ日の続き: 文法の一貫性の点検（DESIGN §11.406）**。試用の提案を受けるのでなく、同じ条件・鍵・並べ方を、それを取るすべての場所に書いて答えを比べた。食い違いを直し、点検をテストにした（`OneMeaningTests`。**語や場所を足したら、その表にも足す**）。
  - **変わった文法**: ピボットの `sort` は行の並びそのもの（`cumsum`・`prev`・`last N`・そこから作る表が沿う。自分に沿う列での `sort` は SR234）。時の言葉は `and`・`or`・`not` で結べる普通の条件。`subset` は空のセルで言えない行を入れない。窓の `sort` は `desc` を取り、空の鍵は最後。名前なしの式の鍵は、問いの `by` と同じ名前で見える。行を読まないピボットの `where` は SR216。
  - **確かめたこと**: 全テスト 2,787 件が Debug で通った。Release は手引きの字数の 1 件だけ落ち、手引きを削って、その組だけ通し直した。ランダム編集 1486〜1491 は 468 回すべて一致（**次は 1492 から**。合成の本に、`sort` 付きピボットの `cumsum`・`prev` とそこから作る表、`desc` の窓を足した）。見本と Lab の 168 冊は前の版と答えが同じ（違いは見出しの `runs(…)` の言い方と、書かれ続けているログの行数だけ）。`Check-Xlsx.ps1` は見本の全部と試しの本で食い違い 0。
  - **見ていないもの**: e2e と VSIX（拡張は触っていない）。点検に入れていない場所: `check`・`mark`・`exclude`・pair の `start`/`end`・`fit`・`chart`・`view`（`mark`・`check`・pair は手で 1 冊だけ試した）。MCP サーバーは配置し直していない（**AI には古い手引きが見える**）。CI は push されていないので通っていない。
  - **正解を仕込んだ架空のサポート案件で測った（2026-12-23、次のセッション）: 24 問中 24 問が正、誤って言い切ったものは 0**。始めに見たこと: CI の最後の走り（`9c4f9d7`）は macOS のランナーを確保できなかっただけの赤、MCP サーバーは `c74c36c` を配置済み。
    1. キットは Lab の `kits/cases/`（commit していない）: `tools/New-Cases.ps1` が `data/`（渡すもの）と `answers/`（正解）を作る。受注連携・ラベル印刷・夜間バッチの 3 案件、計 10 万行、問いは 8 つずつ。回し方と採点の決まりは `README.md`、頼み文は `prompt.md`。
    2. 結果は `results/20261223/README.md`。件数の問いは全部ぴったり、「ログからは言えない」の 3 問も言い切らなかった。本を書いた 13 回のうち断られたのは 4 回で、どれも次の 1 回で直った。
    3. **文法は変えていない**。2 つの案件で同じく断られたのは `spans "h時間m分s秒"`（日を書かないと SR110）だけで、答えには響いていない。ほかに 1 度ずつ: `{晩:date yyyyMMdd}`（`date` は形を取らない）、文字を `&` でつなぐ（誤りの文が正しい書き方を言わない）。
    4. **この測りの限り**: 全問正なので易しすぎて差が見えない。Soro を使わない読みと比べていないので、Soro のおかげかは言えない。1 案件 1 回だけ。
  - **次の候補**（この下の §11.407 の後も残るもの）:
    1. 難しい案件を足す（原因の言葉がログに無い、元の間で記録が食い違う、数十万行、書式の途中の変化）。同じ案件を Soro なし（grep とスクリプト）でも読ませ、正しさ・時間・後から確かめられるかを比べる。
    2. ~~文法を変える基準（正解に届かない原因が文法にあり、2 つ以上の案件で出た時だけ）~~ **この基準は採らない**（2026-12-23 利用者:「正しい分析ができたから今の文法は正しい、とするのは賛成できない」）。下の §11.407。
    3. 上の入れていない場所を点検に足す。手引きの `write` は上限（64,000 字）のすぐ下なので、足すなら削る。
- **2026-12-23、その次: 繰り返し来た要望を根から直した（DESIGN §11.407）**。利用者:「これは、あなたのような AI が使うツールだ。あなた自身が、便利で使いやすい文法だと思えるならそれが正解だ」。答えが正しかったことを文法の良さの証しにしない。
  - **変わった文法**: `by` は分ける（問い・ピボット・対・窓・`all(T by K, 群の条件)`）、`same K` は同じ K の行（集計。`after 印 same 元` は印の、行を名指さなければ尋ねる行の）。`by … of ROW` は無い。字下げした `subset` は上の `subset` の行から。`others NAME` は並んだ `subset` の残り。`marked subset`。条件が空の行は、どの `where` にも入らない（`?? false` は要らない）。`all(T, C)` は C が言えない行では成り立たない。
  - **確かめたこと**: 全テスト 2,824 件が Debug と Release で通った。ランダム編集 1492〜1497（次は 1498 から。入れ子の `subset` と `others` を足した）は 1497 だけ食い違い、前からの誤りだったので直して、その回を通し直した。見本と Lab の 171 冊（`by` を `same` に書き換えた写し）は前の版と答えが同じ（違いは案内の文、書かれ続けているログの行数、`by … of` で断られていた 1 冊が読めるようになったことだけ）。`Check-Xlsx.ps1` は見本の全部と試しの本で食い違い 0（前からの誤りを 1 つ直した: 列の `count(subset)`）。開発機の実物のログでは、警告以上 541 行が入れ子の 3 種類と `others` にちょうど分かれた。
  - **見ていないもの**: e2e と VSIX（色付けの正規表現と、補完の語は変えた）。新しい文法を手引きだけから書けるか（自分以外のセッションで測っていない）。CI は push されていないので通っていない。
  - **次の候補**:
    1. 新しい試用か上の `kits/cases/` で、`same`・字下げの `subset`・`others`・`marked subset` が一度で書かれるか、古い `by` の断りが 1 往復で直るかを見る。**正答の数ではなく、断られた回数、書き直し、遠回りした式で見る**。
    2. §11.407 の「次に考えるもの」: 同じ数を check・ラベル・文に三重に書くこと、「何回起きたか」。
    3. Lab のキットと `trials` の本は古い文法のまま（写しで確かめただけで、変えていない）。
- **2026-12-23、その次: 試用 r112 の提案 7 つ（DESIGN §11.408）**。
  - **変わったこと**: 対の `run 開始 to 終了 gap 10min`（起きた 1 回が 1 行。「何回起きたか」の答え）。20 行に足りない `gap usual` を言う SR316。`runs(… where C)` は C でない行で空。概観が「新しいファイルだけが残っている」と言う。`spans` のある本では、長さの答えにページの言い方も出る。`tasks:logs` は 3 部（`tasks:logs2`・`tasks:logs3`）になり、最初の部分だけで最初の本とページが書ける。見送りは `{NAME:urlpart}` と `span(logs)`。
  - **確かめたこと**: 全テスト 2,833 件が Debug と Release で通った。ランダム編集 1498〜1503（**次は 1504 から**。`run` の対を足した）は、初め 49 回食い違った。どれも §11.407 からの 1 つの誤り（`subset` の名前を変えると、内側の `subset` と `others` が前の名前を読み続ける）で、直して同じ番号を通し直し、468 回すべて一致。見本と Lab の 165 冊は前の版と答えが同じ（違いは案内の文、長さの添え書き、書かれ続けているログの行数。この比べは上の誤りを直す前の版でした。その直しは開いたままの本の編集だけに効く）。SR316 はその 165 冊では 1 つも出ない。`Check-Xlsx.ps1` は見本の全部と `run` の対を持つ本 2 冊で食い違い 0。
  - **見ていないもの**: e2e と VSIX（色付けの正規表現に `run`、補完に `run … to … gap` を足した）。手引きを 3 部にして、読む量と断りが実際に減るか。CI は push されていないので通っていない。
  - **次の候補**:
    1. 新しい試用で見る: `tasks:logs` だけで最初の本が書かれるか、`run` の対が一度で書かれるか、`gap usual` を起きた回数に使わなくなるか。
    2. 同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-23、その次: 試用 r113 の提案（DESIGN §11.409）**。
  - **変わったこと**: `after`・`before`・`around` の `within` が行の数も取る（`any(転送 after this within 1 rows same 元)`、`記録 around (記録 where …) within 3 rows`）。中身は `Soro.Core/Workbook.RowsFrom.cs`。`(表 where C)` を列なしで起点に書ける。`marked 5` は `marked within 5 rows` に替わった（古い形は断る）。文の「直後」と長い窓の主張を言う SR317。SR268・SR270 は対の列の式を、SR216 は `find(…)` を、SR264 は外れた行をまわりと見る形を言う。`run` の対の元の `subset` が、元の表の隠す列を見せていたのを直した。見送りは `next(this …) in X`・`between`・`around this same id`・「切り替えて」の所見。
  - **確かめたこと**: 全テスト 2,852 件が Debug と Release で通った。ランダム編集 1504〜1509（**次は 1510 から**。行の数の `around` と `after` を足した）は 468 回すべて一致。見本と Lab の 173 冊を前の版と比べ、違ったのは 12 冊で、案内の文、隠れるようになった `subset` の列、書かれ続けているログの行数だけ。`Check-Xlsx.ps1` は見本の全部で食い違い 0。行の数の窓の速さは、行が 4 倍で 4.0 倍（行の数に比例）。
  - **見ていないもの**: e2e と VSIX（色付けの正規表現に `rows`、補完の説明を足した）。MCP サーバーは配置し直していない（**AI には古い手引きが見える**）。CI は push されていないので通っていない。
  - **次の候補**:
    1. 新しい試用で見る: 「直後」が `within 1 rows same 元` で書かれるか、外れた主張のまわりが `around (…) within 3 rows` で一度で見られるか、SR317 がうるさくないか。
    2. 同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-23、その次: 試用 r114 の提案（DESIGN §11.410）**。文法は変えていない。
  - **変わったこと**: ページの「2. の再試行」の `2.` で文を切らない（その番号の節がページにあるとき。SR298・SR317 が check を見落としていた）。SR298 は読んだ文を引用する。SR260 が日付（`2026-10-24`）も言う。印の無い表の `marked` と、終わりに書いた `show` に、書ける問いを言う。列が 8 以上の表の `around` は `show` で選べることを言う。`edits` の近い `old` はどこから違うかを言う。概観が、id で束なる 1 つを始めから終わりまで読む問いを書く。見送りは `followed by`・`preceded by`（理由は DESIGN の表）。
  - **確かめたこと**: 全テスト 2,874 件を Debug と Release で回し、2 件（SR260 の文面と、手引き `write` の字数）だけ落ちた。直して、その 2 件を含む 4 つの組だけを通し直した（全体は回し直していない）。ランダム編集 1510〜1515（**次は 1516 から**）は 468 回すべて一致。r114 の本の写しと実物のログで、案内の文を CLI で見た。Lab と見本の 167 冊で、日付の所見は 3 冊（どれもデータの日付）。
  - **見ていないもの**: e2e と VSIX、`Check-Xlsx`（書き出しの式は触っていない）。MCP サーバーは配置し直していない（**AI には古い手引きが見える**）。CI は §11.392 から後が push されていないので通っていない。
  - 利用者に聞いていたこと（語の一覧の所見）は、返事があり、下で済み。
- **2026-12-23、その次: ページの所見は語を見ない（DESIGN §11.411）**。利用者が「良い」と承認した。
  - **決まり**: 所見は、数字の形・ページの作り・本の中身だけで決める。**自然の言葉の一覧を足さない**。
  - **変わったこと**: 打った数は SR268 の 1 つ（SR270・SR272・SR276 を畳んだ）。SR277・SR298・SR317 と、同じ理由で SR312（承認の一覧には無かった）を消した。SR290 も同じ読み方。中身は `Workbook.Query.cs` の `NumbersTyped`。見本 3 冊の文を直した（`504`・`2回目` を `` ` `` に）。
  - **確かめたこと**: 全テスト 2,864 件が Debug と Release で通った。ランダム編集 1516〜1521（**次は 1522 から**）は 468 回すべて一致。Lab と見本の 167 冊で SR268 が出るのは 30 冊、多くて 3 個。
  - **見ていないもの**: e2e と VSIX、`Check-Xlsx`。MCP サーバーは配置し直していない（**AI には古い手引きが見える**）。CI は §11.392 から後が push されていないので通っていない。
  - **次の候補**:
    1. 新しい試用（配置し直した後）で、SR268 がうるさくないか、`` `200` `` と `{{ "…" }}` が正しく使われるかを見る。
    2. 同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-23、その次: 試用 r115 の提案（DESIGN §11.412）**。
  - **変わったこと**: 打った数（SR268）と日付（SR260）を見逃すのは、同じ数を持つ式が同じ文か、となりの表にあるときだけ（ページ全体だった。`Workbook.Query.cs` の `SentencesOf`、SR300 も同じ切り方）。16 進のコードを `0` と比べられる（`hr != 0`。ほかの 10 進の数は断る。`Workbook.Nought`）。外れた `all(T, any(U after this within W))` は、窓を外したときの一番遠い間隔と、1 つも無い行の数を言う（`HowFar`）。手引き `tasks:logs` に、式の `find(…)` と、変わった回数の `count(logs where changed(版))`。見送りは、`count(版) 回` の所見（語の一覧が要る）、1 つの問いに行の問い 2 つ、`between`。
  - **確かめたこと**: 全テスト 2,891 件が Release で通った。Debug は 4 件（古い断りを待つテスト 2 件、1 件は今回足した行、1 件は句点の後の引用）が落ち、直してからはその組だけを通した。ランダム編集 1522〜1527（**次は 1528 から**。`!= 0` と、外れる `within` の check を手に足した）は 468 回すべて一致。Lab と見本の 176 冊を前の版と比べ、新しく言う数は 3 冊に 1 つずつ、どれも当たり。`Check-Xlsx` を 5 冊で。
  - **見ていないもの**: e2e と VSIX。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。CI は §11.392 から後が push されていないので通っていない。
  - **次の候補**:
    1. 配置し直した後の試用で、`hr != 0` と、外れた窓の間隔から窓を決め直す流れが 1 往復で済むかを見る。
    2. 同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-23、その次: 試用 r116 の提案と、終わらないランダム編集（DESIGN §11.413）**。
  - **変わったこと**: 提案 6 つのうち 4 つ（条件の中の `around this within 3 rows`、`all(logs where …, 拒否)`、文の中の `find(…, "{:int}")`、`last(版別)`）は前から書けたので、手引き `tasks:logs` と SR268 の文に出した。`marked` の説明も足した。`{版}?` を文字に戻すのは見送り。`count(A) = count(B)` は、同じ表の行を数えているとき、どの行が違うかを言う（`Workbook.TwoCounts.cs`、SR401・SR264、合っているが別の行なら SR282）。`TABLE show count() marked` は表全体の数を行ごとに並べていた誤りを直した。速さの誤りを 3 つ直した: `subset` の自分の行の上のまとめ（行の数の 3 乗）、`first(表)` を起点にした窓（`SameWhoeverAsks`）、どの速い方法も使えない条件（`=` の残す行だけに尋ねる、`WorthAsking`）。
  - **確かめたこと**: 全テスト 2,922 件が Debug と Release で通った。ランダム編集 1528〜1539（**次は 1540 から**。数を比べる check を手に足した）は、最後の形の Debug で 936 回すべて一致。見本と Lab の 177 冊を前の版と比べ、違いは SR268 の文、書かれ続けている Steam のログの行数、r64 の外れた主張に付いた「どの行が違うか」だけ（SR268 の数と `✓?` の数は同じ）。
  - **ランダム編集の時間**: 同じ 468 回が、直す前は 24 分で終わらず止めた。直した後は Debug で 3 分 57 秒（次の 1534〜1539 は 3 分 04 秒）。`-Configuration Release` はおよそ半分（3 つ目を直す前に、5 分 28 秒と 2 分 52 秒）。**既定は Debug のまま**（名前の見張り `NamesAgainstRows` は Debug だけで動く）。急ぐときや、もう一度回すときは Release。いつもの 3 倍を超えたら待たず、まだ動いている回を `SORO_FUZZ_TRACE=1` で走らせ直し、止まった手の式を小さい本で測る。
  - **見ていないもの**: `Check-Xlsx`（書き出しの式は触っていない）、e2e と VSIX。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。CI は §11.392 から後が push されていないので通っていない。
  - **次の候補**:
    1. 配置し直した後の試用で、手引きに出した 4 つの形が一度で書かれるかを見る。
    2. 同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-24: 表の下の `level` に色を付けた（DESIGN §11.414）**。利用者の依頼。色付けの語の漏れは、これからは `CompletionGrammarTests` が落ちて言う。**VSIX を入れ直すまで、画面の色は変わらない**。画面では見ていない。次の候補は上と同じ。
- **2026-12-24、その次: 試用 r117 の提案（DESIGN §11.415）**。
  - **変わったこと**: `same K` は直前に名指した行の K（`after 印.時刻 same 元`、`after this.終了.時刻 … same wc` を読む。`after this.終了 same 版` が黙って始まりの行の版を読んでいた誤りも直した。`CallExpr.ByOf`、`NameSeg.OfRow`）。`only(T show K by K)` は K の値（組の行数だった）。`by K` の対が、元の表を時の語だけで数えて答えが変わるときに SR318（`Workbook.OfEveryKey.cs`。列・問い・ページ）。フォルダの調べは、読めないバイナリのファイルについて、ページで断るよう言う。手引き `tasks:logs` の「何回起きたか」の行が、`by 元` に `same 元` の無い式を教えていたのを直した。見送りは、対の `by` を `during this` が引き継ぐ案（理由は §11.415）、`{版}?`、行の問い 2 つ。
  - **確かめたこと**: 全テスト 2,963 件が Debug と Release で通った（その後、使われない書き出しの判定を消し、Release をもう一度通した）。ランダム編集 1540〜1545（**次は 1546 から**。`run` の対に `after this.終 same K` を足した）は Debug で 468 回すべて一致、3 分 25 秒。見本と Lab の 178 冊は前の版と答えも所見も同じで、SR318 は 0。r117 の本と実物のログで、14 の行に SR318 が出ること、`only` が 4 になること、`after this.終了.時刻 within 5min same wc` が読めることを見た。速さは `ScalingProbe` で行 4 倍に 3.0 倍。`Check-Xlsx` は小さい本 1 冊で食い違い 0。
  - **見ていないもの**: e2e と VSIX。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。CI は §11.392 から後が push されていないので通っていない。
  - **次の候補**:
    1. 配置し直した後の試用で、`by K` の対に `same K` が一度で書かれるか、書かれなければ SR318 で直るかを見る。
    2. `first(成功 after this)` が別の K の行を拾うことは、SR318 は言わない（絞った理由は §11.415）。試用で誤りが出たら、範囲を見直す。
    3. 同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-24: push した（利用者の依頼、`49dcb40` まで）。CI は Linux で 2 件が赤、macOS は前と同じくランナーが割り当てられず**。Windows・e2e・extension は緑。
  - 製品の誤り 1 つ: `Server.MarkedLines` が `ConcurrentDictionary` をそのまま `OrderBy` していて、写す間に印が入ると CSV のグリッドの行の要求が落ちた。`ToArray()` を先に通した（**`ConcurrentDictionary` に LINQ の `OrderBy`・`ToList` を直接付けない**）。間合いの誤りなので、手元では起こしていない。
  - テストの誤り 1 つ: `While_a_book_is_exported_…` は、並んで送られる 2 つの返事の順を見ていた。書き出しを始めで止めて見る形にした。
  - この直し（`e72df3f`）を push した後の CI は、すべて緑だった。
- **2026-12-24、その次: 試用 r118 の提案（DESIGN §11.416）**。文法は変えていない。
  - **変わったこと**: 外れた `within 3 rows` が、何行先にあるか、反対側ならどこかを言う（`HowFar`）。読めない `find`・`col`・`subset` の行から続く「その名前は無い」の所見を出さない（`Book.UnreadColumns`・`FollowsUnread`）。**前からの誤り**: ページの `{{ check … }}` と問いは、`any(無い名 before this within 3 rows)` を黙って false と読み、`not any(…)` に ✓ を付けていた（`Worked` を通す）。`count(無い名)` は SR212 でなく SR201。問いで、書いた値がどのセルにも無いと、答えの前に近い値を言う（`Workbook.HeldNowhere.cs`）。`containing` などには `at` を言う。手引き `tasks:logs` に、対の `at this same 元`、真偽の `by`、`changed(版 by 発信)`。見送りは `{版}?`・`{{ §4 }}`・「〜自体は」の所見（理由は §11.416）。
  - **確かめたこと**: 全テスト 2,983 件が Debug と Release で通った。ランダム編集 1546〜1551（**次は 1552 から**。外れる `within N rows` の check を足した）は Debug で 468 回すべて一致。Lab と見本の 179 冊のうち、読める本は前の版と答えも所見も同じ。違った 43 冊はどれも読めない行を持つ古い本で、無い名前の言い方と、消えた続きの所見、無い名前に付いていた ✓ が消えたこと（2 冊）。r118 の本と実物のログで、外れた 9 行に距離と反対側が出ること、`any(処理 at this same 元)` が真になることを見た。速さは `ScalingProbe` で行 4 倍に 1.6 倍。
  - **見ていないもの**: e2e と VSIX、`Check-Xlsx`（書き出しの式は触っていない）。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。CI は、この変更を push した後に見る。
  - **次の候補**:
    1. 配置し直した後の試用で、外れた行の窓が 1 往復で直るか、「〜の間に書かれた」が対の `at this` で書かれるかを見る。
    2. 上の 1・2（r117）と、同じ数を check・ラベル・文に三重に書くこと（§11.407 から残る）。
- **2026-12-24、その次: 試用 r119 の提案（DESIGN §11.417）**。
  - **変わったこと**: `each file`（ファイル 1 つが 1 行。`FilesEach.cs`、`TableDecl.EachFile`。`GlobFiles` の `whole` は、zip の中や `.gz` を開けずに返す）。並べたファイルは 1 つずつ引用符に（まとめて 1 つに入れたものは断る）。`soro_explain` は `first(回).回復`・`印.COL` を受け、対の行の `this` を始まりから終わりまでで見せる。`id in 失敗.id`・`where same id as 失敗` の断りが `any(失敗 same id)` を言う。手引き `tasks:logs` と `write`（64,000 字の上限まで残りわずか。足すときは何かを短く）。見送りは `subset … as Info`、集計の中の `by`、`回#1`、✓ の位置（理由は §11.417）。
  - **確かめたこと**: 全テスト 3,004 件が Debug と Release で通った。Lab と見本の 180 冊は、SR268 の文に 1 句増えたほかは前の版と同じ。r119 の本の写しと実物のログで、読めないファイル 21 が引けることを見た。
  - **ランダム編集 1552〜1557 は 468 回のうち 12 回が不一致（次は 1558 から）**。前のコミット `fba1536` でも同じ 12 回が落ちるので、今回の変更の前からの誤り。**まだ直していない**: `reconcile` 1556、`measure` 1555、`estimate` 1555、`(many rows)` 1553（どれも disk・open・outline の 3 通りとも）。見えている共通点は、輪になった式（SR215・SR305・SR303）を持つ本で、前の本から作ると、開き直した本と輪の言い方が違うこと。
  - **見ていないもの**: e2e と VSIX、`Check-Xlsx`、`ScalingProbe`。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。
  - **次の候補**:
    1. 上のランダム編集の 4 つ（同じ種で必ず起きる）。
    2. 配置し直した後の試用で、読めないファイルの数が `each file` で書かれるかを見る。
- **2026-12-24、その次: 試用 r120 の提案（DESIGN §11.418）**。**文法を変えた**。
  - **変わったこと**: `none(T where …)`（`any` と同じ道に載る `count(…) = 0`。`FailingOf` が外れた数と最初の行と問いを言う）。列の後ろの `?` は文字（`find 内容 "Client/{版}?"`）、`{版}\?` は断る、`]`・`)` の後は `\?` のまま（`PatternRows.Closes`・`LetterAfterAColumn`・`NoBackslash`。`TableDecl.Format` は書いたままの書式）。`any(T, C)`・`none(T, C)` の断り。SR268 は `only(find(T.列, "…"))` を先に言い、一覧は表・段落をはさんでも数える（`ItemsUnder`）。overview の「What went up over time」（`Workbook.Versions.cs`）。手引きの「1 件も無い」は `none` にそろえた。見送りは `T.列 find "…"`、`show count`、`since`（理由は §11.418）。
  - **確かめたこと**: 全テスト 3,022 件が Debug と Release で通った（手引きの長さの 1 件は、文を縮めてからそのテストだけを回した）。ランダム編集 1558〜1563（**次は 1564 から**。`none` の check を足した）は Debug で 468 回すべて一致。Lab と見本の 181 冊を前の版と比べ、SR268 の文のほかに違ったのは `{版}?` か `{版}\?` を書いた 19 冊だけ: 14 冊（r92〜r111）はまた読め、5 冊（r112・r116・r117・r118・r120）は `\` を取るまで読めない。r120 の本の写しと実物のログで、版の列を除いても overview が 10 版を言う（全体で 3 秒）。`Check-Xlsx` は `none` の本 1 冊。
  - **見ていないもの**: e2e と VSIX（`tmLanguage` に `any`・`all`・`none` の色を足した）、`ScalingProbe`。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。手引き `write` は 64,000 字の上限まで 80 字ほど（見出しだけ残る 3.2・3.3 などは `write:logs` の分で、そこを短くしても `write` は減らない）。
  - **次の候補**:
    1. 上（r119）のランダム編集の 4 つ。同じ種で必ず起きる。まだ手を付けていない。
    2. 配置し直した後の試用で、`none(…)` と `{版}?` が一度で書かれるか、版の行に気づくかを見る。
- **2026-12-24、その次: 試用 r121 の提案（DESIGN §11.419）**。足した語・消した語は無い。
  - **変わったこと**: 集計がなめる行を名指す所で、行の列でも本の表でもある名前は SR203 で断る（`Workbook.EitherWrong`。対の端 `終了` と `subset 終了`: `count(終了 during this)` が 1、`any(終了 after this within 1min)` が黙って false だった）。定義の時点では断らない（対の列が元の行の列を隠すのは §11.296 の決まり）。問いは、どのセルにも無い値を `or` の中と `around (T where …)` の中でも言う。0 行の上の `all(T where C, …)` は SR282（`✓?`、`EveryOfNone`）。`count(A) / countDistinct(A.K)` がどの組も同じ数なら SR319（`Workbook.AsManyEach.cs`）。SR268 は、対の列と `only(… by …)`・`all(… by …, count() = N)` を先に言う。手引き `tasks:logs` に 2 か所。見送りは `{版 to "?"}`、`each(…)`（前から `all(T by K, count() = N)`）、本の置き場所の断りの文。
  - **確かめたこと**: 全テスト 3,037 件が Debug と Release で通った（r118 の「`or` の中は見ない」のテスト 1 件は、決まりを変えたので直した）。見本と Lab の 180 冊を前の版と比べ、SR203 は 0、新しい `✓?` は 4 冊の 7 つでどれも当たり（1 行も無い行についての「どれも ✓」）。ほかの違いは書かれ続けているログの行数だけ。ランダム編集 1564〜1569（**次は 1570 から**）は Debug で 468 回すべて一致、3 分 27 秒。
  - **気づき**: 集計の中の群の問い（`only(T show count() by K)`）は、本を読むときに作る表なので、所見の中の `Evaluate(…)` からは尋ねられない（その本が同じ問いを書いていれば偶然通る）。所見で確かめるときは、群の問いを使わない式で。
  - **見ていないもの**: e2e と VSIX、`Check-Xlsx`（書き出しの式は触っていない）、`ScalingProbe`。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。
  - **作業ツリーに別のセッションの未コミットの変更がある**（pair のタブの絵: `BookModel.cs`・`PairTests.cs`・`grid.js` と、CHANGELOG・HANDOFF の各 1 か所）。このコミットには入れていない。
  - **次の候補**:
    1. r119 のランダム編集の 4 つ（同じ種で必ず起きる。まだ手を付けていない）。
    2. MCP の書き込みの境界（利用者の資料 `~\Downloads\soro-book-folder-boundary-addendum.md`、2026-12-24）: 向きを利用者に答えた。決まったら実装。
    3. 配置し直した後の試用で、対の端と subset の名前が重なったとき SR203 の 1 往復で直るか、「ずつ」が `only`・`all … by` で書かれるかを見る。
- **2026-12-24、その次: 信頼していないフォルダでも拡張が立つ（DESIGN §11.420、利用者の指摘）**。
  - **変わったこと**: `package.json` に `untrustedWorkspaces: limited`。制限モードでは `src/restricted.ts`: 色は付く、言語サーバーは起こさない、本を開くと 1 度訳を知らせる、プレビューは訳とボタンのページ、CSV は文字、コマンドは訳を言う。信頼されたら読み直さずに始まる（`activate` → `start`）。`docs/SECURITY-REVIEW.md` の 1 段を直した。
  - **確かめたこと**: `tools/Test-Extension.ps1 -Restricted`（新しい。`test/e2e-restricted`）が実物の VS Code の制限モードで通った。いつもの e2e（`-Build`）も全部通った。`npm run typecheck`・`build`。
  - **見ていないもの**: 画面の見た目、信頼した後に始まり直す道（e2e から押せない）、CI（`-Restricted` を ci.yml に足していない）。**VSIX を入れ直すまで、利用者の VS Code は前のまま**（`tools/Package-And-Install.ps1`）。
  - **利用者の向き（2026-12-24）**: 守りのために止めるとき、利用者が「壊れている」と受け取る止め方をしない。止めた訳と直し方を、止めた所で言う。MCP の境界を決めるときもこの物差しで。
- **2026-12-24、その次: MCP の書き込みの境界（DESIGN §11.421、利用者が向きを承認）**。上の「次の候補 2」は済み。
  - **変わったこと**: `Soro.Mcp/WriteGuard.cs` が、書いてよいかを言う唯一の場所。新しいファイルはどこでも、Soro が書いたままのファイルはどこでも、本のフォルダの中は今までどおり、それ以外の既存のファイルは利用者に尋ねる（elicitation。尋ねられなければ断って訳と直し方を言う）。roots は「その中なら尋ねない」だけで、読むのは `WriteGuard.Roots` の 1 か所（**SDK から roots が消えたら、そのメソッドと `roots` の引数を消すだけ**）。`BookTools` から `OutsideRoots`・`Keeping`・`Outside`・`WhereToWrite` を消した。`soro_proposeBook`・`soro_solve` は境界に尋ねない。`docs/SECURITY-REVIEW.md` と手引き `tasks` の 1 文を直した。
  - **確かめたこと**: 実物の MCP（`soro-dev`、Claude Code）で、roots の外の CSV への `soro_editRows` が 52 分待ってから書き、同じフォルダへの 2 度目はすぐ書いた（問いが利用者の画面に出て、承認まで待った: 利用者が確かめた）。`ToolTests` の境界のテストを書き直した。全テスト 3,038 件が Debug と Release で通った。
  - **見ていないもの**: elicitation の無いクライアントの実物、利用者が断ったとき・答えないとき（呼び出しは答えを待ち続ける）、書き出しの上書きを尋ねる道の実物、VS Code の chat。MCP サーバーは配置し直していない（`tools/Deploy-Mcp.ps1` と `/mcp`）。
  - ~~残る判断: `replace: true` は AI が付けられる~~ 利用者が承認し、尋ねる形にした（下）。
- **2026-12-24、その次: 読んでいない本の置き換えも利用者に尋ねる、`replace` を消した（DESIGN §11.422、利用者が承認）**。
  - **変わったこと**: `soro_proposeBook` の `replace` の引数は無い。全文（`text`・`draft`）が、このセッションが読んでいない既存の本の場所に来たら、サーバーが利用者に尋ねる（`WriteGuard.Ask`、`BookWriter.Unread`）。良いと言われた本は、その姿でいる間は覚える（`BookTools.ReplaceSaid`）。断られた・尋ねられないときは、今までの断りの文にその旨を足す。核の `BookWriter.Propose` の `replace` は「利用者が良いと言った」の意味で残る。道具の説明、手引き `tasks`、`docs/SECURITY-REVIEW.md` を直した。
  - **確かめたこと**: 実物の MCP（`soro-dev`、Claude Code）で、読んでいない本への全文が利用者に尋ねて待ち、承認の後に置き換えた。全テスト 3,038 件が Debug と Release で通った。
  - **見ていないもの**: 利用者が断ったとき、尋ねられないクライアントの実物。MCP サーバーは配置し直していない（**AI には `replace` のある古い説明が見える**。`tools/Deploy-Mcp.ps1` と `/mcp`）。
  - **次の候補**: r119 のランダム編集の 4 つ（未着手）。配置し直した後の試用で、既存の本にぶつかったとき（r121 のつまずき 1）に、別のパスへ書く道が 1 往復で選ばれるかを見る。
- **2026-12-24、その次: 試用 r122 の提案（DESIGN §11.423）**。足した語・消した語は無い。
  - **変わったこと**: 行を尋ねる列（`first`・`last`・`largest`・`smallest` の表の行、その `.列`）が表の全部の行で空なら SR321（info、`Workbook.FindsNoRow.cs`。探した表の行の数を添える）。外れた `within N rows` の所見は、行の数の後ろに時間の距離も言う（`HowFar` の `timed`。`, in time 0:00:04.178`）。`nearest`・`closest`・`previous`・`preceding`・`following` の断りが `last(TABLE before this)`・`first(TABLE after this)` を言う（`Workbook.Eval.cs` の `Instead`）。`only(countDistinct(T.列) by K)` の断りが、書いた式から `only(T show countDistinct(列) by K)` を作る（`ExprParser.NoGroups`）。手引き `tasks:logs` に 2 句（いちばん近い前の行、`{{ 窓 }}以内` と空白なしで書ける）。
  - **見送り**（理由は §11.423 の表）: 新しい語 `nearest(…)`・`rows(…)`、`only(集計 by K)`、`attempts`・`spacing`、`find` の `?` の別の書き方、群の中の `any(拒否)` の読み替え（前から断って書き方を言う）、下書きの `pid`・`tid`。
  - **注意**: 対の表は、元の表の `subset` の列（真偽）を同じ名前で持つ。「表の名前か、その行の列か」を `t.Find(名前)` で見ると、対の列の `first(終了 after this)` を列と取り違える（SR321 が最初 1 つも出なかった）。`AsksRow(call, ctx)` で見る。
  - **確かめたこと**: 全テスト 3,045 件が Debug と Release で通った。ランダム編集 1570〜1575（**次は 1576 から**）は Debug で 468 回すべて一致、3 分 18 秒。Lab と見本の 183 冊を前の版と比べ、所見は 1 つも違わない（SR321 は 0 個。違ったのは書かれ続けている Steam のログを読む 7 冊の行数だけ）。r122 の本の写しと実物のログで、SR321（書き手が最初に書いた形に戻すと出る）、`in time 0:00:04.178`、断りの文 2 つを見た（CLI と MCP の `soro-dev`）。
  - **見ていないもの**: e2e と VSIX（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）、`ScalingProbe`（SR321 は 10 万行までの表で、行を尋ねる列のセルを全部読む: SR267 と同じ重さ）。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。CI は push の後に見る。
  - **作業ツリーの別のセッションの未コミットの変更**（pair のタブの絵: `BookModel.cs`・`PairTests.cs`・`grid.js`、CHANGELOG と HANDOFF の各 1 か所）は、今回もコミットに入れていない。
  - **次の候補**:
    1. r119 のランダム編集の 4 つ（同じ種で必ず起きる。まだ手を付けていない）。
    2. 配置し直した後の試用で、行の窓が外れたとき時間の幅がデータから選ばれるか（`within 5s` のように）、空の列に SR321 の 1 往復で気づくか、`nearest` を書かずに `last(… before this)` が書かれるかを見る。
- **2026-12-24、その次: ファイルの表（`each file`）がフォルダを言う（DESIGN §11.424、利用者の提案）**。
  - **変わったこと**: プレビューの出どころの行に `C:\…\logs のファイル · 1 ファイルが 1 行、中身は読まない`（フォルダは押すと OS で開く。いくつものフォルダなら共通のフォルダと数）。ファイルを読むほかの表は、その行にマウスを置くとフォルダ。`soro_readBook` の表の頭にも `, a row a file (nothing of what it holds is read), in C:\…`。`FilesEach.Folder`・`Said`、`TableModel` の `EachFile`・`Folder`・`Folders`、`grid.js` の `drawWhere`、ページの知らせ `openFolder`（`src/pageMessages.ts`）、`extension.ts` の `openFolder`、日本語の文言 8 つ。自動の `about` にはしなかった（理由は §11.424）。
  - **注意**: 複数のファイルを読む表は、同じ名前の「読む表」を `Source` に持つ（`古い src=古い`）。「ファイルの表そのものか」を `Source == null` で見ると、パターンが 2 つ以上のファイルに当たる表が外れる。`FilesRead` が空かどうかで見る。
  - **見ていないもの**: 実物の VS Code でフォルダが開くこと（試験台では、リンクが出て `openFolder` が送られる所まで）、リモートの窓、macOS・Linux。**VSIX を入れ直すまで利用者の VS Code は前のまま**（`tools/Package-And-Install.ps1`）。MCP サーバーも配置し直していない。
- **2026-12-24、その次: 試用 r123 の提案（DESIGN §11.425）**。足した語・消した語は無い（`show zone`・`burst`・id を借りる短い形は、どれも前からある書き方の 2 つ目になるので見送り。理由は §11.425 の表）。
  - **変わったこと**: (1) ゾーンを書かないログの「書かれた時計」を、最後の行とファイルの更新時刻から言い当てる（`Workbook.Clock.cs` の `ClockOfFiles`・`ClockFound`）。本が読む時計と違うときだけ、`TABLE overview` の 2 行目と、フォルダの下書きの表の下の `zone +00:00`。(2) **`filename` が読む時刻も、表と本の `zone` が違えば動く**（前は動かず、同じファイルの行と 9 時間ずれた。`PrepareCsv` が `Column.Into` を置き、`Formed` が動かす）。(3) overview が、Warn 以上で一緒に出る型（`242 rows of 7 kinds, 45 times`）と、id の無い行が 1 つの id の行の間にあること（列の式つき）を言う（`Workbook.Together.cs`）。(4) `at "FILE:N"` の空の行、ページの一覧の下の表の前の空白の行。手引きは `tasks:logs` の 2 と `write` 3.3 のゾーンの段に 1 文ずつ（`tasks:logs` は 14,000 字の上限の際: 一緒に出る型と id の無い行は、overview の文そのものが書き方を言うので手引きには足していない）。
  - **答えが変わる本**: `filename` で時刻を読み、表の下と余白で別の `zone` を言う本（その列が本の時計に動く）。
  - **注意**: 時計の言い当ては所見（SR）にしていない: ファイルの更新時刻は増分の入力に入っていないので、overview（尋ねるたびに計算）と下書きだけ。`ClockOfFiles` は機械の時計を見ない。機械の時計しだいなのは「言うかどうか」だけで、テストは本に `zone` を書くか +05:45 で作る。
  - **確かめたこと**: `HundredTwentyThirdTimeTests` 7 件。実物の OneDrive のログ（この機械）で、overview の 3 つの文、下書きの `zone +00:00`、`zone +00:00`＋`zone +09:00` で行とファイル名の時刻が揃って動くこと、`col 所属 = id ?? last(…).id` が 254 行に id を付けること（計算 2 秒）を CLI と MCP の `soro-dev` で見た。全テストは 3,055 件が Debug と Release で通った（すべての変更の後）。ランダム編集は下の 2 行。
  - **見ていないもの**: e2e と VSIX（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない。`filename` の時刻を動かした列の Excel への書き出しは見ていない: 値で出るはず）、macOS・Linux でのファイルの更新時刻（CI のテストが見る）、プレビューで一覧の下の表。MCP サーバーは配置し直していない（**AI には古い手引きが見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。
  - **残したもの**（§11.425 の「見送ったもの」）: 列の型で書式を言う時刻（`col x : datetime "MM/dd/yyyy"`）は `zone` が違っても動かない（前からの穴、直し方は書いた）。同期されるフォルダに本を置くときの一言。下書きの `.otc` の表。
  - **ランダム編集 1576〜1581 で、1580 番の many rows が 3 通りとも落ちた（前からの不具合、直した）**: 開き直した本が `IndexOutOfRangeException`。`where` のある表の下で、場所（`after this.at`、`at` が列でない）から引いた行の番号が、読む表のものだった（`RowAtPlace`、§11.425 の終わり）。直した後、1580 番は 3 通りとも一致。**直す前に落ちる単体テストは作れていない**（足したテストは直す前でも通る: 読む表が渡る条件を突き止めていない。再現はその番号で）。
  - **直した後のランダム編集 1582〜1587（468 回、3 分 20 秒）: 1582 番の sales.soro だけが 3 通りとも落ちた（前からのもの、直していない）**。手順 12 で、合成の編集が `(error)` という名前の列を式に書き（`max(t_3 show count() where (error) is not empty by (error))`、`col 率 = count(t_3 same (error)) / …`）、開き直した本が `SyntaxException: expected ')' but found 'show'`（`BookParser.Reader.PutTogether` ← `ExprParser.Parse`）で開けない。今回の変更とは無関係（構文の道。その本に `filename` も `zone` も無い）。最小の手順は 0・9・10・11・12（`t_3 from byRegion` に `where total is not empty`・`sort region desc`・`top 6`、orders.csv の 2 行目の日付を `7` に）。r119 の 4 つと同じ類かは見ていない。再現: `$env:SORO_FUZZ='1'; $env:SORO_FUZZ_STEPS='24'; $env:SORO_FUZZ_FROM='1582'` で `--filter "FullyQualifiedName~RandomEditTests&DisplayName~sales"`。**次は 1588 から**。
  - **次の候補**: 上の 1582 番と r119 のランダム編集の 4 つ（まだ手を付けていない）。配置し直した後の試用で、下書きの `zone +00:00` を見て余白の `zone` が書かれるか、「written together」を見て回で数えるか、`所属` の列が書かれるかを見る。
- **2026-12-24、その次: 試用 r124 の提案（DESIGN §11.426）**。足した語・消した語は無い。文法の提案 5 つ（真偽の `col` を subset に、`時刻 during A to B`、`same 所属` 1 つに、`pair … by 所属 span …`、`only(… by …)`）は、どれも前からある書き方の 2 つ目になるので見送り、その書き方へ導く文を直した（理由は §11.426 の表）。新しい所見は SR322。
  - **変わったこと**: (1) `count(logs where 時刻 during A to B)` の誤りが「`during` は行について言い、前に列を取らない」と書き方を言う（`Workbook.Eval.cs` の `NoCondition`。前は式に無い `and` を言った）。問いの `時刻 >= A and 時刻 <= B` の案内は書ける形を添え、その表の時刻の列のときだけ出る。(2) overview の id を借りる列は、挟まれて書く書き手だけに絞る（`col 所属 = id ?? if(発信 = "Chk", last(…).id, empty)`。`AmongOneThing` が書き手も数える）。尋ね方は `same 所属`、id ごとのピボットの列の書き方（`count(where …)`、`last(COLUMN where …)`）と行からの読み方も言う。(3) SR294 は条件には `subset NAME where …` を言う。ページの引用は `after this`・`same K` の式も見る（前は `this.` の字だけ）。(4) **SR322**（info、`Workbook.EveryUnheld.cs`）: 「すべて」「どの…も」・every と言い、`{{ }}` を持ち、文とその後ろに check・`all(`・`none(`・`any(`・`only(` が無い文。(5) ピボットの下の `last(where C).列` の断りが `last(COLUMN where C)` を言う。(6) **読んでいない本を置き換えるとき、元の本を `%LOCALAPPDATA%\Soro\replaced` に 30 日残す**（`BookWriter.Keep`・`KeptIn`）。答えが「利用者が良いと言った」と残した場所を言う。手引き `tasks:logs` に「id のあるログは窓でなく id で」（上限 14,000 字の際: 3 か所を縮めて収めた）。
  - **r124 の上書きの経緯**: 記録（`~/.claude/projects` の JSONL）では、`soro_proposeBook` は `replace` なしの `text`、サーバーは §11.422 の版、答えは 17 秒後。サーバーは elicitation で尋ね、yes が返っている。**利用者に確かめた（2026-12-24）: 問いは画面に出て、利用者が承認した**。§11.422 の問いは働いている（境界の文書は直さない）。AI には問いが見えないので、試用の記録は「尋ねもせず」と書く: 今は答えがそう言う。
  - **確かめたこと**: `HundredTwentyFourthTimeTests` 12 件。全テスト 3,067 件が Debug と Release で通った（SR294 の文面を見る r77 の 1 件は期待値を直し、そのクラスだけ回し直した）。r124 の本の写しと実物の OneDrive のログで、(1)(2)(3) と、id ごとのピボット（604 行、`max(DL.試行)` 9、`DL[元, 所属].結果`）を CLI で見た。SR322 は Lab の本ぜんぶに当てた（23 件、うち弱い言い方 5 件を語から外した。外した後は当て直していない）。
  - **ランダム編集 1588〜1593（468 回、3 分 22 秒）: 1590 番の orders.soro だけが 3 通りとも落ちた（前からのもの、直していない。次は 1594 から）**。前のコミット `5cd587e` を別の作業ツリーに出して同じ番号を回し、同じく 1 冊が 3 通りとも落ちるのを見た。手順 22（表 `受注` を `受注_5` に改名）の後、前の本から作った本にだけ `SR201 line 78 (t_2.f_3): 't_2', whose row asks, has no column '佐藤'` が残る（開き直した本には無い）。最小の手順は 2（`pivot p_1 from 担当別`）・4（`table t_2 from 月別` と `join 目標 on 計 = 目標額`）・6（t_2 の下に `col f_3 = count(担当別.一月の最大 where 一月の最大 = this.佐藤)`）・8（`担当別` を `used_4.soro` に移して `use`）・14（50 行目の `rows 月` を注釈に）・22。再現: `$env:SORO_FUZZ='1'; $env:SORO_FUZZ_STEPS='24'; $env:SORO_FUZZ_FROM='1590'` で `--filter "FullyQualifiedName~RandomEditTests"`（1 プロセスで 7 分。`DisplayName~orders` は、この版では表示名が見本の丸ごとのパスで当たらなかった）。
  - **見ていないもの**: e2e と VSIX（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）、`ScalingProbe`（熱い道は触っていない: `NoCondition` は誤りのときだけ、SR322 はページの文字だけ）。Lab と見本の本を前の版と 1 冊ずつ比べてはいない。置き換えの控えは単体テストだけで、実物の MCP（問いに yes）では見ていない。MCP サーバーは配置し直していない（**AI には古い手引き・古い overview が見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。
  - **作業ツリーの別のセッションの未コミットの変更**（pair のタブの絵: `BookModel.cs`・`PairTests.cs`・`grid.js`、CHANGELOG と HANDOFF の各 1 か所）は、今回もコミットに入れていない。
  - **次の候補**:
    1. 1590 番（上）、1582 番と r119 のランダム編集の 4 つ（どれもまだ手を付けていない）。
    2. 配置し直した後の試用で、`所属` の列が書き手つきで書かれるか、id ごとのピボットが書かれるか、「すべて」の文に check が付くか（付かなければ SR322 の 1 往復で直るか）を見る。
- **2026-12-24、その次: ランダム編集で残っていた 6 つを直した（DESIGN §11.427）**。1590（orders）、1582（sales）、r119 の 4 つ（reconcile 1556、measure 1555、estimate 1555、many rows 1553）。足した語・消した語は無い。
  - **原因は 5 つ**（表は §11.427）: (1) 名前の事前の確かめが「ピボットが作れた」ことを記録していなかった（事実 `FactKey.Made`、`UnsureNoted`）。(2) 集計の中の問い（`max(T show … by K)`）のキーが式で `where` がその名前を言うと本が開けなかった（**合成の編集に限らない、利用者の本でも起きる**。`BookParser.Made` の `Sayable`）。(3) `cumsum` の「その間だけの和」を続きまで足す道が、セルを残さない印を進めていなかった。(4) 行を 1 つも残さない表が、並べ替えの列を読んだと記録していなかった（estimate の 1555 番もこれで通った）。(5) pair の「どの行が終わりか」が、作っている最中に尋ねられると入れ子でもう一度作り、行の数だけ深くなった（`t_endRowsTold`、尋ねたセルは SR305）。
  - **確かめたこと**: 6 つの番号は、その本の 3 通りとも一致。回帰テストを 5 つ足し（`EditsOfEachKindTests` の 4 つ × 3 通り、`HundredSeventhTimeTests` の 1 行）、4 つは直す前の版で落ちることを見た（(2) は足したときに落ちた）。全テスト 3,080 件が Debug と Release で通った。**ランダム編集 1594〜1599（468 回、3 分 4 秒）と 1600〜1611（`-Runs 12`、936 回、5 分 53 秒、ピーク 18.4 GB）は全部一致。次は 1612 から**。いま分かっている食い違いは無い。
  - **CI**: 始めに見た `66fad31` の走りは赤だが、macOS のジョブが 15 分で cancelled（ログなし。12-19 から続くランナーの件）で、Windows・Ubuntu・e2e・拡張は緑。この回のコミット（`c9fb10f` から）は未 push: push の後に `gh run list` で見る。
  - **道具**: `SORO_FUZZ_BOOK=orders.soro,disk`（`RandomEditTests`）で 1 冊（と 1 つの持ち方）だけを回せる。1 つの番号の見直しが、7 分から数秒になった（many rows は 1 通り 1 分半）。`SORO_FUZZ_ONLY=2,4,6` と併せて使う。
  - **見ていないもの**: e2e と VSIX（拡張には触っていない）、`Check-Xlsx`（集計の中の問いが元の表に足す隠れた列の名前が変わった: 式のキーのときの Excel のシートの見出し。実物の Excel では見ていない）、`ScalingProbe`（`EndRow` の頭に集合を 1 度見る分と、`Chosen` の `Note` が増えただけ）。Lab と見本の本を前の版と 1 冊ずつ比べてはいない。MCP サーバーは配置し直していない（`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。
  - **作業ツリーの別のセッションの未コミットの変更**（pair のタブの絵: `BookModel.cs`・`PairTests.cs`・`grid.js`、CHANGELOG と HANDOFF の各 1 か所）は、今回もコミットに入れていない。
  - **`Remember` の再入は一律には止めない、見張りを入れた**（利用者と相談、同じ日。§11.427 の注意）: 覚えは 35 か所ほどが同じ形（辞書を見る → 無ければ作る → 終わってから置く）で、止めたのは `EndRow` だけ。Debug のテストでは、同じ覚えが 8 段を超えて入れ子になると例外で落ちる（`Workbook.MemosDeep`・`Deeper`、`Workbook.Units.cs`）。見張りつきで全テスト 3,080 件（Debug）と、**ランダム編集 1612〜1623（936 回、6 分 23 秒）は全部一致。次は 1624 から**。ランダム編集で「made within itself N deep (…)」が出たら、名指された覚えを、その覚えに合った形で直す。
- **2026-12-24、その次: 試用 r125 の提案（DESIGN §11.428）**。足した語・消した語は無い。新しい所見は **SR323**（warning）。文法の提案 5 つ（外に行の無い `this` を誤りに・`as b`、`filled`、`count(subsets of …)`・`partition(…)`、`same(… by …, …)`、推測の印）は足さなかった（理由は §11.428 の表）。
  - **いちばん大事だった「黙って 0」の原因は `this` ではなかった**: `count(BITS注記 where last(id before this same 元) = 所属)` の `last(id …)` は表を名指さないので subset の行を読み（§11.359 のとおり）、その行に `id` が無い。`last(logs.id …)` なら 254。書き手が確かめに使った `BITS注記 col x = …` だけが元の表の全行を読んでいて（前からの食い違い）、診断を誤らせた。
  - **変わったこと**: (1) SR323（`Workbook.EmptyAmong.cs`）: subset の行を読む集計・窓が、その subset のどの行でも空で元の表では空でない列を読むとき。本（値・check・列・subset からのピボットの列・ページの引用）と、問いの答えの下。subset を名指した `count`・`countDistinct` には言わない。(2) subset に尋ねる `col` は subset の行を読む（`OfSubsetRows`: 表を名指さない集計に subset の名前を入れて、表の頭の行の後ろに差し込む。案内は「under `table logs`, which 'X' is rows of」。表を名指さない窓は断って 2 つの書き方を言う）。(3) overview の `所属` の式は `last(id before this same 元)`（`Workbook.OfOneThing.cs`）。(4) コンマで並べた問いは 1 つずつ答え、全部が答えられなかったときだけ誤りの印（MCP の `isError`、CLI の 1）。(5) 問いが場所（`at`・`….at`）を見せるとき、既定の `at` を足さない。(6) SR268 は、番号つきの節（1 から N、2 つ以上）の最初より前に書かれた N を言わない。(7) 下書きの `filename` の注に、時刻は行と同じ `zone` で読むと 1 句。
  - **確かめたこと**: `HundredTwentyFifthTimeTests` 8 件。全テスト 3,088 件が Debug と Release で通った（Debug の全体は、subset を名指した `count` を外す 1 行の前の版。その後はこのクラスだけ Debug で回し直し、Release の全体はその後の版）。r125 の本の写しと実物の OneDrive のログで (1)〜(7) を CLI で見た（(5) は単体テストだけ: CLI は `places` を必ず言う）。**ランダム編集 1624〜1629（468 回、6 分 40 秒、ピーク 20.9 GB）は全部一致。次は 1630 から**。Lab の試用の本と見本ぜんぶに当てて、SR323 は 0 個（偽の指摘なし）。
  - **見ていないもの**: e2e と VSIX（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）、`ScalingProbe`（SR323 は、subset を読む集計ごとに、その列の最初の空でないセルまでを読む: ふつうは 1 セル。全部空のときだけ subset と元の表の列を 1 度ずつ読む。10 万行までの subset）。MCP 経由（`soro-dev`）では見ていない。MCP サーバーは配置し直していない（**AI には古い overview と、古い `col` の読み方が見える**。`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し）。
  - **捕まえないもの（§11.428 の 1）**: subset の行の上の、表を名指さない集計が、空でない別の答えを返す誤り（`count(失敗 where count(same 元) > 100)` を「ファイルの行が 100 を超える」のつもりで）。次に出たら、答えの注で「subset の行」と言う形から考える。
  - Lab の `trials/README.md` に r125 の行を足した（Lab の commit は利用者か Lab のセッション）。
  - **作業ツリーの別のセッションの未コミットの変更**（pair のタブの絵: `BookModel.cs`・`PairTests.cs`・`grid.js`、CHANGELOG と HANDOFF の各 1 か所）は、今回もコミットに入れていない（CHANGELOG と HANDOFF は、HEAD の版に自分の分だけを足したものを index に置いた）。
  - **次の候補**: 配置し直した後の試用で、subset の行の上の集計に表の名前が書かれるか、SR323 の 1 往復で直るか、overview の短い `所属` が書かれるかを見る。
- **2026-12-24、その次: 試用 r126 の提案（DESIGN §11.429）**。足した語・消した語は無い。新しい所見は **SR324**（warning）。提案 6 つのうち入れたのは 3 つ、文法の提案（対の `with logs within 10ms`、行の問いを 2 つ並べる）と、書き手だけの subset への info、手引きの 1 行は足さなかった（理由は §11.429 の表）。
  - **変わったこと**: (1) 対の行に尋ねる `all(対, any(U during this))` が外れたとき、所見が「すぐ外」（始まりの前・終わりの後で、隣の回よりこの回に近い行）を言う: 何回にあるか、いちばん遠い距離、`around this within 6ms`（`JustOutside`、`Workbook.Eval.cs` の `HowFar` の隣）。(2) **SR324**（`Workbook.NumberAsText.cs`）: `内容 has "hr=0x0"` のように、`find` の数の列がある所を文字で比べ、列の比較に置き換えた条件と行が食い違うとき。本と、問いの答えの前。(3) コンマで並べた式の問いでも、条件についての注（SR313・どのセルにも無い値・SR324）を 1 つずつ言う（前は 1 つも出なかった: `OfConditions`）。(4) 下書きの `filename` の時刻の名前は `ファイル時刻`（前は `開始` で、対の端の名前とかぶった）。手引き `tasks` の表の `filename` の例も同じ名前に。
  - **確かめたこと**: `HundredTwentySixthTimeTests` 4 件。全テスト 3,092 件が Debug と Release で通った。r126 の本の写しと実物の OneDrive のログで (1)〜(3) を CLI で見た（(4) は単体テスト）。**ランダム編集 1630〜1635（468 回、7 分 56 秒、ピーク 13.4 GB）は全部一致。次は 1636 から**。Lab の試用の本と見本 183 冊に当てて、SR324 も「すぐ外」の文も 0 個（偽の指摘なし）。
  - **見ていないもの**: e2e と VSIX（拡張には触っていない）、`Check-Xlsx`（書き出しの式は触っていない）、`ScalingProbe`（SR324 は、当たる条件 1 つにつき表を 3〜4 回数える。`has` と `find` の数の列が同じ列を読み、文字が数を含むときだけ）。MCP 経由（`soro-dev`）では見ていない。MCP サーバーは配置し直していない（`tools/Deploy-Mcp.ps1` と `/mcp` の入れ直し: **AI には古い下書きの名前 `開始` と、古い所見が見える**）。
  - **捕まえないもの**: ピボットの行の `during`（隣の行との近さが決まらない）、`has` の左が列の名前でない条件（`lower(内容) has …`）、`find(…)` を式の中に直に書いた数（列になっていないもの）。
  - **次の候補**: 配置し直した後の試用で、`during this` の外れが 1 往復で `around this within …` に直るか、SR324 が出たとき列の比較に書き直されるか、下書きの `ファイル時刻` がそのまま使われるかを見る。
- **2026-12-24、その次（同じセッション）: コードレビュー 2026-12-24（Lab の `reviews/20261224-43ddaf6/`、DESIGN §11.430）**。利用者がレビューのファイルを渡した。静的なレビューなので、1 件ずつ CLI で再現してから直した（表は §11.430）。
  - **変わったこと**: (1) **「同じ」は 1 つの値で言う**（`Workbook.One`、`Workbook.Build.cs`）: `MatchKey`・ピボットの `GroupKey`・`Identity`・`GroupOf` がどれもこれを通る。**文字のない文字 `""` は空のセル**（`ApplyType` がセルに置かない）: `same` の 1 列目だけ空と `""` を分ける決まり（§11.52）は無くなり、`SameBy` の `first`、Excel への書き出しの回り道 `TellsNothing` を消した。(2) **書き出しは本の読むファイル・`use` の本・本そのものを上書きしない**（`Exported.OfTheBook`、実体の場所で。`XlsxExport.Write`・`TabExport.Write` の中で見る。出力の種類もそこで見る）。`WhereItIs` は `Exported` へ移した。(3) **未読の本への `block`・`rename` の `edits` と `soro_solve` の書き込みは利用者に尋ね、元を残す**（`BookWriter.Propose` の `unseen`、`KeepUnread`）。(4) `end = next` の対も、鍵の種類が合わなければ SR303（`BegunNext`）。(5) 型で書式を言った時刻（`: datetime "yyyy/MM/dd HH:mm:ss"`、`z` なし）も本の時計へ動く。(6) SR323 は、1 つの列だけを読む式の引数（`last(id ?? empty …)`）、表の下の `mark where`、ほかの表の行を残す `where` も見る。(7) 書き込みを尋ねる問いが、リンクの実体の場所も見せる。手引き `tasks` の古い語 `by` を `same` に。
  - **再現しなかったもの**: 優先 1（空セルの変種 NoRow・NoStep）。列のセルは前から `ApplyType` が 1 つにしていた。鍵の入口でも 1 つにしてある。
  - **答えが変わる本**: 式の結果が `""` のセルを持つ本（`count(列)`・`countDistinct`・`same`・ピボットの群・`??`）、型で書式を言った時刻の列を持ち表と本で別の `zone` を言う本、`end = next` の対で鍵の種類が混ざる本。
  - **直していないもの（レビューの「その他」）**: `use` 先の本の `mark` や外の CSV が変わったときの★の表示の行（Held）と、消えた表の `_asked` が残ること（言語サーバー）。尋ねるファイルが最初の 1 件で止まること（安全の話ではない）。表のキーの索引と `join` の `on` の文字のキー（§11.355 の判断: 日付と日時が合わない）。新しい文法（入れ子の subset・`others`・対の `run`・`within N rows`・`each file`・`none(`）を使う見本が無いこと。SR320〜323 が手引きに無いこと。SBOM が sums の対象外。
  - **確かめたこと**: `ReviewOf1224Tests` 8 件。全テスト 3,100 件が Debug と Release で通った。**ランダム編集 1636〜1641（468 回、3 分 6 秒、ピーク 16.9 GB）と、コミット `8e247a3` の後の 1642〜1653（`-Runs 12`、936 回、5 分 57 秒、ピーク 20.1 GB）は全部一致。次は 1654 から**。Lab の試用の本 183 冊と見本を前の版（r126 の後）と比べ、違いは書かれ続けているログの行数 1 行だけ（所見も check も同じ）。`Check-Xlsx`（実物の Excel）: 見本 25 冊は全部一致、空と `""` の混ざる列の `same`（式で書かれるようになった）の本も 30 個が一致。
  - **Excel と食い違うもの（直していない）**: 型の無い 1 つの列に、時刻の引き算の長さ（`10:00:12 - 10:00:00`）と秒の数（`12s`）が混ざるとき、本は 2 つを同じと言い（`same`・ピボット・`countDistinct`）、Excel は別と言う（レビューの例の本で 4 個。Excel の日時の引き算は浮動小数で、12 秒ちょうどにならないためと見ている: 確かめてはいない。直す前の版でどうだったかも見ていない）。直すなら、時刻の引き算から来る列を `same`・群の鍵に使う式を値で書く。
  - **見ていないもの**: e2e と VSIX（言語サーバーの `soro/export` に断りを足した: 画面では見ていない）、MCP 経由の問い（`block`・solve の elicitation は、単体テストは `BookWriter.Propose` まで。実物のクライアントでは見ていない）、`ScalingProbe`（`One` は鍵ごとに 1 度の switch。行のキーは `KeyOfRow` を前と同じに引く）。MCP サーバーは配置し直していない。
- **2026-12-24、その次（同じセッション）: 道具が作る名前・言う名前を全部英語に（DESIGN §11.431）**。利用者:「日本語は使わないほうが良い」「全部英語にして」。
  - **文法に関わる名前が 3 つ変わった（読めなくなる本がある）**: `level` の行が作る列は `level`（前は `重さ`）、`format` の無いログの列は `message`（前は `内容`）、`rest` の既定は `body`（前は `本文`）。下書き・overview・`soro new` の名前、誤り・所見・補完・MCP の説明の例、手引き 2 冊と `SUPPORT_LOGS`・`FEATURES` の例も英語。対応表と、キーワードを避けた名前の選び方は §11.431。
  - **作り**: 対応表（日本語 → 英語）を、コードのコメントでない行・落ちたテストのファイル・手引きに機械的に当て、残りを手で直した。手引きは別のエージェントが語の対応（289 語）を作り、置き換えた後に 1 冊ずつ通読して直した。`PivotAdvisor` の日本語の文と `japanese` の引数は消した（VS Code の画面が日本語でも、作る本は英語）。
  - **日本語のまま（読む側）**: レベルや見出しの語、SR322 の「すべて・どれも」、`万`・`億`、`2027年1月`、単位、`spans` の例、拡張の画面の l10n。
  - **手引きの大きさの上限を上げた**（字数。英語の名前は字が増える）: §11.431。足すときは今までどおり別の所を削る。
  - **Lab の試用の本は直していない**（記録）: `重さ`・`内容` を読む本は今の版で名前が無いと言われる。Lab の `kits/` の文に古い名前があれば Lab のセッションが直す。
  - **見ていないもの**: VSIX の色付け・補完の窓を画面で、MCP 経由（配置し直していない: **今の AI には日本語の下書きと手引きが見える**）、`Check-Xlsx`（書き出しの式は触っていない）、ランダム編集（名前だけ。増分の作りは触っていない）。


- ~~次のセッションの仕事（利用者が決めた、2026-12-20）: まず 520 番を見る~~ 済み（上）。以下は書いたときの記録。
  1. 始めに CI（`gh run list --limit 5`）と、未 push の 4 つのコミットを確かめる。
  2. 上の再現の手順で、`estimate` の "open" だけが落ちることを確かめる（`SORO_FUZZ_TRACE=1` と `SORO_FUZZ_LOG` で手順と本を残す）。手順は 1（単価表の下に `where 役割 = "実装"`）、5（`table t_1 from 役割別` に `left join 単価表 on 割合 = 単価`）、7（単価表の下に `col f_2 = first(役割別 where 工数 is not empty after this.単価).工数`）、8（`md` の塊）、10（単価表の下に `key 役割` をもう 1 行）、12（エディタの文を 3 編集前に戻す: 開いたままの版だけの手）。
  3. 見当: 食い違うのは SR211 の所見の行の数（`[4 rows` と `[3 rows`）だけ。"outline"・"disk" は一致するので、エディタで開いた版の「戻す」で、型の誤りを数える所（列 `役割 : 単価表` のセルの誤りを本の所見にまとめる所）が前の版の行を数え直していない、と読む。まず「戻す」をしない最小の手順で出るかを見て、次に所見をまとめる所（`[N rows, first …]` を作る所）が何を記録しているかを見る。今日の 3 つの直し（`ShownOf`・`PathWrong` の結合の列・`MadeOf`）と同じ「読んだものの記録漏れ」かどうかを先に確かめる。
  4. 直したら、直す前の版で落ちるテストを足し、全テスト（Release と Debug）、ランダム編集の深い回（522 から）。
  5. その後は、新しい試用（r92）があれば受ける: `subset` が手引きから書かれるか、`count(名前)` と `where 名前` を書き分けるか、`around` の集まりが使われるか、`flag` の提案が止むか。








- **計測データの試用（Lab の `kits/measure`、r44・r45。DESIGN §11.184）の指摘は全部済み**（F0024 §11.185、F0039 §11.187、F0026 §11.188、F0027・F0040 §11.190、F0028 §11.201、F0029 §11.202、F0031 §11.204、F0033〜F0038 ほか）。日付が下に並ぶ線の穴は §11.241 で埋めた（時の場所に描く）。型は今も単位を換算しない（SR302 が `in` を言う）。

- **Soro-Lab の `feedback/open/`**: 残りは F0018 だけ（§11.212 で入れた。実物の Slack での確認待ち: 上の「次にすること」）。
- c01 の 9 件は全部閉じた。最後の 2 つは利用者が案を選んだもの:
  - **F0003 → DESIGN §11.178**: 本の `zone` は本全体の時計。ゾーンつきで書かれた時刻を、セルを読むとき（`ParseData`）にそこへ動かす。`zone` を言わずゾーン違いの表を持つ本には SR228 を 1 件（`ZonesApart`）。**答えが変わる本**: `zone` を言っていて別のゾーンつきの時刻を読む本、余白と表の下で別の `zone` を言う本（Unix 時刻も本の時計になる: §11.165 を変えた）。
  - **F0009 の残り → DESIGN §11.179**: ページが引くグラフを PNG と SVG で書き出す。新しいプロジェクト `Soro.Charts`（SkiaSharp 4.159.0。`soro-mcp`・`soro`・言語サーバーが読む）。プレビューの Export でページを書き出すとき（`soro/exportTab`）も同じ絵が付く。`grid.js` の描き方を移したもの: **プレビューのグラフの描き方を変えたら、`Soro.Charts/ChartPicture.cs` も同じに直す**。絵は Windows で目で見た（棒・線・円）。macOS・Linux では CI のテストが通ることだけ（字の見た目は見ていない）。
- **リリースの前に見ること**: `Soro.Charts` の分、VSIX と zip は 1 つにつき展開して 9〜16 MB 増える（手元の publish で見た。SkiaSharp のシンボル `libSkiaSharp.pdb` 96 MB は `Directory.Build.targets` で外してある: 外れていることを、workflow の成果物でも見る）。`release.yml` は変えていない（`dotnet publish` がネイティブを隣に置く）。8 つの RID のネイティブは NuGet の中にあることを確かめた（linux-arm、linux-musl-x64 も）。配布の形で絵が描けること、macOS・Linux での字の見た目は、まだ見ていない。
- **レビューの残り**（DESIGN §11.176 の「直していないもの」）: 保存・solve・CSV の書き出しは、メッセージを読む所から外した（DESIGN §11.181）。本の書き出し（`soro/export`・`soro/exportTab`）も外した（§11.183: その間、同じ本を尋ねるものだけが待つ）。計算のゲートの見捨て道は §11.216 で入れた。solve は §11.215 で止められるようにした（時間の上限は置かない）。roots の見張りの fail-open は、roots の廃止と一緒に決める（下の「判断待ち」）。
- `editors/vscode/package.json` の `version` は 0.1.0 のまま（タグから合わせる決まり）。手元で作った VSIX は 0.1.0 になり、Marketplace の 0.2.0 より古く見える: 手元で入れて試すときに困るなら、決まりを変える。

**0.2.0 を出した**（2026-12-14、利用者がタグを打って push した。0.1.0 は 2026-12-12）。出たことを確かめた（2026-12-14）: GitHub Release `v0.2.0` に 14 個（VSIX が 8 つのプラットフォーム、CLI と MCP サーバーの zip・tar.gz が 6 つ）、リリースノートは `CHANGELOG.md` の 0.2.0 の節。Marketplace（`yotsuda.soro`）に 0.2.0 が 8 つのプラットフォームで出ている（0.1.0 は win32-x64 だけだった）。Release の workflow も、その前の CI も成功。main は origin と同じ。試用は r42 まで対応済み。次の版はまだ何も入っていない。

### 残っていること

**速くできるが、作っていないもの**（利用者と相談: 試用で遅いと言われてから。DESIGN §11.175）

- 区間の `median`・`percentile`・`countDistinct`（順位を区間で引く木で対数時間にできる。メモリが行数 × 対数だけ要る）。
- 文字の大小の条件（列にレベルと読める文字が無いときだけ、1 つの順に並べられる）。
- 等しい列が無く、大小が 2 列以上に掛かる条件（式は読まないが、絞った行の数に比例する）。

**分かっていて直していないもの**

- **ランダム編集は出尽くしていない。** 番号を変えるたびに新しい食い違いが出た（最後の 396 回は全部一致）。増分の作りを触ったら、新しい番号で深い回を回す（`$env:SORO_FUZZ='6'; $env:SORO_FUZZ_STEPS='24'; $env:SORO_FUZZ_FROM='92'`: 91 までは使った（80〜85、§11.182 の後の 86〜91 は食い違いなし）。66・73・75・79 で出たものは直した（DESIGN §11.180）。いま分かっている食い違いは無いが、番号を変えるたびに出てきたので、次の番号でも出うる。**2 つの回を同時に走らせない**: 一時フォルダを消し合い、「ファイルが無い」という偽の食い違いが出る）。6 回 × 24 手は、いまは 20 分ほど（`trends.soro` の番号 78 が、見せる手ごとに 11 秒ほどかかる: 手順 4 が `rows id` × `across date` の幅の広いピボットを足し、以後は手ごとに、開き直した本とそのピボットの全部を書き出して比べるため。見せない手は 10 ms ほどで、増分の計算が遅いのではない。食い違いは無い）。深い回は `RandomEditTests` だけを `--filter` で回す: 全テストと一緒に回すと 17 分かかった。
- 行のある表で、型を書いていない列を誰も読まないとき（`hide` した列など）、型が「未定」か推した型かが計算の順で変わりうる。0 行の場合だけ直した。
- 行のある表で、列を見つけたがセルを読まない使い方は、事実として記録していない（熱い道に足さないため）。ハーネスでは出ていない。
- 同じ大きさ・同じ時刻で中身だけ違うファイルの書き換えは見分けない（レビューも指摘。MCP・CLI の `BookCache` はこの見分けだけが頼り）。
- 本を同時に複数スレッドで読むと `RowStates` の辞書が壊れる（今は一度に 1 人しか読まない作り）。

**確かめていないもの**

- MCP 経由（サーバーを作り直して入れ直した実物では通していない。`BookCache` はテストで通している）。
- 本と CSV の外の入力（`zone local`、パスの環境変数、既定のコードページ）。
- ~~`Soro.Bench` の `names:` の本番の数字~~ 測った（2026-12-17、DESIGN §11.273 の表）。
- **画面で人が見ていないもの**: タブの一覧、ページのチャート、補完の窓、`join` の表、MCP を尋ねる通知、JSON のログをグリッドで開くところ。e2e は画面の中を見ない。

**利用者の判断待ち・前からのもの**

- ~~SQLite・LiteDB の `.db` を読むか（新しい依存）~~ 読む（2026-12-19 利用者が決めた。DESIGN §11.317）。
- ~~**Slack 向けの書き出しを足すか**~~ **決まった（2026-12-15、§11.212: 書き方は足さず、図を添付する形）**。以下は決める前の記録（Soro-Lab F0018 の残り。表を等幅のコードブロックに、見出しを太字に。Slack が何を描くかを確かめてから: DESIGN §11.183）。グラフの絵の下の数字の表は残し、「chart: 名前 (bar)」の行だけ絵に置き換えた。以下は決める前の記録: (1) グラフを絵で書き出したとき、その下の数字の表を付けるか（今は付ける: F0009 の望み。試用は「絵を貼れる先では冗長」）。(2) Slack 向けの書き出し（表を等幅のコードブロックに、見出しを太字に）を足すか。
- ~~本の書き出しを、メッセージを読む所から外すか、どう外すか~~ **済み（2026-12-14、利用者:「お勧め通りに」。DESIGN §11.183）**。以下は決める前の記録。（DESIGN §11.181 の「外さなかったもの」。2026-12-14、利用者が不在の間に見つけた）: 本は一度に 1 人しか読まない作りで、それを守っているのが「1 つずつ順に答える」こと。案は (a) 書き出し用に本をもう 1 つ計算する（安全、大きな本では計算がもう 1 度）、(b) 本を読むハンドラのすべてが本ごとの順番を待つ（約 60 のハンドラ）、(c) 本を同時に読めるようにする。勧めは (b): 保存で作った `InTurn` と同じ形で、本を同時に読むことはない。
- MCP の roots が廃止予定（`BookTools.OutsideRoots` の見張りが roots で動いている。SDK が消すとコンパイルできなくなる）。
- グリッドの「見出しなし」（形だけ決めて作っていない）。
- 試用の種類: ログでないデータでの試用は、r37（JSON の行）と r44・r45（計測データ）。syslog、Web サーバーのアクセスログ、log4j は合成のテストだけ。
- `VSCE_PAT` と npm のトークンの期限は確かめていない。
- ~~手元の未追跡のサンプルと `work.soro` の変更~~ 利用者の指示で戻し・消した（2026-12-19:「work.soro は元に戻して。repo で管理されていないファイルなら削除して良い」）。いまは `samples` に repo の外のファイルは無く、全テストは 0 件の失敗。

### 道具（2026-12-14 に足したもの）

- `RandomEditTests`: 増分の結果を、ランダムな編集の各手で、開き直した本と比べる。落ちたら最小の手順を言う。`SORO_FUZZ`（回数）、`SORO_FUZZ_STEPS`、`SORO_FUZZ_FROM`、`SORO_FUZZ_ONLY=2,5,10`（その手順だけ）、`SORO_FUZZ_LOG`（経過）、`SORO_FUZZ_TRACE=1`。
- `EditsOfEachKindTests`: 編集の種類ごと。`RowsInTimeTests`: 速い道の答えを、1 行ずつ数えた結果・行ごとの道の答えと突き合わせる。
- `ScalingProbeTests`: 書き方ごとに、行が 4 倍で時間が何倍になるか（`SORO_PROBE_LOG` にファイル名を入れたときだけ走る。比が 16 に近いものが「行 × 行」。数十 ms の比はぶれるので、気になる書き方は `SORO_PROBE_ROWS=16000,64000` と `SORO_PROBE_ONLY=名前;名前` で測り直す。Release で回す）。文法を足したら、ここに 1 行足して回す。
- `Soro.Bench` の `names:`: 値や表の名前を読む式、条件つきの集計。


## 1. 現在地（2026-12-05 に書いたもの。その後は「いま」と §2）

（0.1.0 は 2026-12-12、0.2.0 は 2026-12-14 に出した。）git のリポジトリは `C:\MyProj\Soro` にある（2026-12-05 に作った。ブランチは main。リモートは https://github.com/yotsuda/soro 、公開。push はユーザー）。README は英語で、ある。**ライセンスは Apache-2.0**（2026-12-05 ユーザー決定。マネタイズは期待しない）:
`LICENSE`・`NOTICE`・`THIRD-PARTY-NOTICES.md` がある。依存を足したら THIRD-PARTY-NOTICES.md に書く。Lily#（GPL）のコードを写さない。

- 名前は **Soro**（揃。そろばん（算盤）の「そろ」でもあり、ソルバー（solver）でもある: 2026-12-06・07 にユーザーが README に足した）、拡張子は `.soro`（2026-12-05 ユーザー決定）。その日の途中までは Daicho（台帳、`.dch`）だった: 「大腸」と
  同じ音であること、同名で分野の近い VS Code 拡張があったこと、当初より高機能になったことから改名した。古い名前はどこにも
  残していない（後方互換を入れない決まり）。候補と重なりの調べは: Masume・Kaname・Tabrix・Keisen・Tashika・Awase など。
  Soro は npm にだけ同名（放置された 1.0.0）があり、検索では Stellar の Soroban が混ざる。商標は調べていない
- **1 つの拡張に 2 つの層**（ユーザー決定）: CSV の層（CSV だけで使えるグリッド）が土台、本の層がその上
- .NET 10、`Soro.Core` / `Soro.Cli` / `Soro.Lsp` / `Soro.Mcp` / `Soro.Bench` / `Soro.Tests`、拡張は `editors/vscode`

### CSV の層（DESIGN 10 章）

- 増分の木（`CsvTree`、red-green の green にあたる `GreenRecord`）: 編集で読み直すのは当たったレコードだけ。ほかは同じ
  オブジェクトを共有する
- シート（`CsvSheet`）: 見えている行だけ読む、Excel からの貼り付け（数と日付を直す）、カット、コピー、セルの場所、
  ファイルだけからわかる誤り（見出し、欄が多い行）
- 言語サーバー: CSV は増分同期。`soro/sheet/*` と、変わった知らせ。開いている CSV のセルに誤りを出す
- グリッド（`media/grid.js`、CSV を開いて Ctrl+K V）: 行の仮想化、範囲の選択、コピー・カット・貼り付け・空にする、
  列の幅（見出しの区切り線をドラッグ、ダブルクリックで見えているセルに合わせる。覚えるのは開いている間だけ）、
  エディタへ飛ぶ、エディタのカーソルがあるセルを示す（行は下線、セルは選択の青枠。青枠が動くのは、人がキーかマウスで
  カーソルを動かしたときだけ。グリッドの貼り付けやカットでカーソルが動いても、選んだ範囲は残す）、合計・平均・個数

- **50 MB を超える CSV**（DESIGN 10.7、`Tools/CsvFile.cs`）: VS Code が拡張に渡さないので、サーバーがディスクから読む。閲覧用
  （選択・コピー・ジャンプ。貼り付けとカットは断る）。633 MB で開くのに 0.8 秒

- **CSV を開くと、最初からグリッドが開く。グリッドが編集の場所**（DESIGN 10.8、ユーザー決定）: カスタムエディタ
  `soro.sheet`（`src/sheetEditor.ts`）、サーバーの `soro/store/*`（`Server.Store.cs`）、核は `Tools/CsvStore.cs`
  （ディスクのファイル＋メモリ上の変更）。セルの入力、貼り付け、カット、元に戻す、保存。大きさは問わない
  （618 MB でセルを打つのに 0.3 ms、保存 2 秒）。テキストの横のプレビュー（Ctrl+K V）も残っている
- **検索（Ctrl+F）と列フィルタ（Ctrl+Shift+L）**（DESIGN 10.8、`Tools/CsvStore.View.cs`）: 618 MB でフィルタ 0.2〜0.35 秒、
  検索は最悪 1 秒。フィルタの下でもセルを打てる。次は並べ替え、置換、行と列の挿入・削除、そして本（ピボット）を
  `CsvStore` から読ませること

### 本の層（DESIGN 1〜9 章）

- 本を読む: `book`、`value`、`table`、`pivot`、`key`、`col`、`total`、`check`、`warn`、`note`。型、単位、集計、`cumsum`・`prev`
- 誤りの報告（DESIGN 4 章）。本が読めなかった CSV のセルは、CSV のそのセルにも出る
- CSV を木から読み、変わらなかった行のセルと、ピボットの小計を使い回す（DESIGN 10.6）。`by` つきの集計は索引で引く
- 本のグリッド（DESIGN 5 章、本を開いて Ctrl+K V）: CSV と同じ画面。上に検算と誤りのまとめ、表はタブ、計算の列は色つき、
  外れた行は赤、合計は下に固定。貼り付けは、データの列を CSV に書き、計算の列は本の結果と突き合わせて食い違いを報告する
- **Excel への書き出し**（DESIGN 6.1、`Tools/XlsxExport.cs`・`ExcelFormula.cs`）: 値でなく数式。表は Excel のテーブル、式は列の名前、
  ピボットは元の表を集計する数式、`value` は名前つきのセル、`check` は TRUE/FALSE のセル。数式に直せない列（`cumsum`・`prev`）は
  値で書いて報告する。CLI の `soro export`、MCP の `soro_export`、VS Code のコマンド「Excel に書き出す」
- CLI（`soro`）: `check`（`--json`）、`explain`、`query`、`inspect`、`export`
- MCP サーバー（`soro-mcp`、DESIGN 7 章）: readGuide / inspectFile / readBook / proposeBook / explain / query / editRows / export。
  mcp-sitter でつないで一通り使った。Claude Code への登録はまだ（`tools/Deploy-Mcp.ps1`）

### 確かめたことと、確かめていないこと

- 自動テスト 233 件（`dotnet test Soro.slnx`）: 核、木、シート、サーバー（パイプ）、書き出したブックの形と数式、見本 5 つ
  （`samples/orders` は、書き方をひととおり使う見本）
  - 使い回した計算が、何も覚えていない計算と全セル同じになること（`IncrementalBookTests`）
  - 小計から出した集計が、行を 1 つずつ見た集計と同じになること（同じ集計を条件つきで並べて、検算で比べる）
- **本物の Excel で検算**（`tools/Check-Xlsx.ps1`、2026-12-05 に Excel 16 で）: 見本 5 つを書き出して Excel に開かせ、Excel が計算した値と
  Soro の値を数式のセルごとに比べる。数式 264 個が全部一致、修復なし。書き出しを直したら、これを走らせる
- **実物の VS Code で 19 項目**（CSV がグリッドで開くこと、セルの入力、VS Code の元に戻す・保存・破棄、ほかが書いたときの読み直し、60 MB のファイルの編集と保存を含む。2026-12-05 の最後の実行では本物のクリップボードで通った）。以前の数え方:（50 MB を超える CSV をディスクから見ることを含む）（`tools/Test-Extension.ps1`、2026-12-05 に VS Code 1.149 で全部通過）: 拡張の起動とサーバーの開始、
  CSV のグリッド、貼り付けが 1 つの編集になり Ctrl+Z で戻り保存されないこと、末尾への貼り付け、コピーとカット、セルからエディタへ、
  本のグリッド、未保存の CSV が本に届くこと、計算の列にかかる貼り付け、説明、CSV のセルに出る誤り、本の誤り、
  両方の画面のスクリプトが動いていること
- 画面の見た目は `test/grid-harness.html` を Chrome で開いて見た（作り物の 100 万行の CSV、見本の本、明暗のテーマ）
- **確かめていないこと**:
  - **本物のクリップボードの読み書き**。上のテストを走らせたとき画面がロックされていて、Windows がクリップボードを使わせなかった
    （PowerShell からも読み書きできなかった）。テストは代わりの入れ物で通した。ロックされていないときに走らせれば、本物で試す
  - VS Code の中での画面の見た目（描かれたものは、テストからは見えない）と、キーボードとマウスの操作。
    **実際に漏れた**: セルのダブルクリックでエディタへ飛ばなかった（2026-12-05 ユーザーが見つけた）。飛ぶ処理は VS Code の
    テストで通っていたが、「画面でダブルクリックが起きるか」は誰も見ていなかった。押すたびにセルを作り直していたので、
    ブラウザが 2 回のクリックを同じ場所と認めなかった。選択は色を塗り替えるだけにし、ダブルクリックは 2 回目の押下から取る。
    もう 1 つ漏れた: エディタのカーソルで遠い行へ移ると、グリッドが行を描き直さず、追従が止まった（スクロールの知らせと
    次のフレームを待って描いていた。カーソルの知らせを受けたらその場で描くように直した）。
    **画面の操作を直したら、`test/grid-harness.html` を Chrome で開いて、その操作そのもの（ダブルクリック、ドラッグ、キー）を
    行い、下の帯に出る「sent: …」で、届いたものを確かめる**
  - VS Code の中の受け渡しの速さ、メモリ
- 速さ（DESIGN 10.5 に表）: 100 万行で、CSV は打ってからグリッドの行が返るまで 0.45 ms、描き直し 2.7 ms。本の再計算は
  10 万行で 0.01 秒、100 万行で 0.09 秒（最初の計算は 0.35 秒と 3.8 秒）

## 2. 2026-12-06 の現在地と、次にすること

テストは 1,284 個（§11.175 まで。手元に未追跡のサンプルがあると、その分 `RandomEditTests` が増える: この機械では 1,296 個）（`dotnet test`、1 分半ほど。2026-12-14、0.2.0 を出す前）。実物の VS Code の試験は 46 項目（`tools/Test-Extension.ps1 -TimeoutSeconds 300 -Build`、2026-12-14 に全部通った。いつもは 2 分弱だが、機械が重いと 170 秒でも足りない）。本を書き換えるテストがまれに落ちていたのは、ファイルの置き換えをやり直さなかったため（直した。§11.122）。`Versions_typed_while…` も一度だけ落ちた。こちらは文面がなく、原因は分かっていない。e2e は `tools/Test-Extension.ps1 -TimeoutSeconds 150`（大きなファイルの手順を足したので 110 秒では足りないことがある）。

### この日に入れたもの（細部は DESIGN の該当の節）

- 文法: 日付の部分（`日付.year`・`.month`・`.day`・`.yearMonth`。関数の `month()` は無い）、**`join`**（3.20。
  `left join`・`full join`・`as`）。見本は `samples/join` と、英語の `samples/sales`（README の例そのもの）。
- 本を打つとき（3.17）: 補完を広げた（列の値の例、`=` のあとの値、新しい名前の所の行の型、`sort … desc`、
  `from` のあとのフォルダ、`join` の行）、関数の引数の説明（signatureHelp）、文書の単語の候補を切った。
- プレビュー: セル・列名・合計の行のクリックで、本のその行へ（キーはグリッドに残る）。
- アイコン: 拡張のフォント（`icons/*.svg` → `npm run icons`。ファイル名は中身のハッシュつき、番号も自動）。
  本を開くボタンは Σ、エクスポートは Lily# と同じ形。`tiers.svg` は予備。
- 大きなファイル（10 章）: 先頭を先に見せる（64 MB 以上）、保存の進み具合、控えは変更分だけ、並べ替えのメモリ、
  使ったメモリを返す、索引は 1 行 9 バイト。
- 後始末: 一時フォルダに残さない（復元用の写し、保存の書きかけ、テストのフォルダ）。配布版はサーバーを写さず動かす。
  同時に開いたウィンドウがサーバーの写しを消し合う不具合を直した。
- リリースの用意: `.github/workflows`（ci・release。Kakiwari の写し）、`CHANGELOG.md`、`docs/RELEASE.md`、
  拡張の README、`docs/FEATURES.md`（機能の全部）。README は「CSV を表として開く → コードとしての表計算」の順に書き直した。
- 同じ日の後半: 並べ替えを速く（プロセッサで分ける）、保存のあとのなめ直しを省く、ピボットの詳細の行から `rows` の列を
  外す、MCP は初回に 1 度尋ねる（外すコマンドも。Lily#・Kakiwari と形を揃えた）、拡張は VS Code と一緒に始まるが
  サーバーは要るときに起こす、`where`・`sort` に自分の計算列（3.13）、**文章**（` ```md `、3.21）、文章の中の引用
  `{{ … }}` と **`page`**（3.22）、文章の中のフェンスと Lily# の楽譜（3.23）、**JSON の行を表として読む**（3.24。
  読むだけ。`JsonRows` が一時フォルダに CSV として書き出す。グリッドは `soro.rows`、「グリッドで開く」）、
  **列の位置が決まった文字のファイル**（3.27。`widths`。「新しい本」で区切りを選ぶ画面）、**日時の型 `datetime`**（3.25。部分 `.date`・`.hour` など）、**長さの型 `timespan`**（3.26。日付・日時の引き算。`10min`・`3d`）。見本は `samples/logs`（Excel で照合済み）。

### リリースを止めているもの（0.1.0 の前の記録。1 と 2 は済み、3 は今も残る）

1. ~~保存でファイルが 19 バイト短くなった件~~ **原因が分かり、直した（2026-12-07）。保存は正しかった。**
   ユーザーが、そのファイルを作った手順（`F:\tmp\make-test-csv.md`: 乱数の種が決まった C# の生成コード）を見つけた。
   同じファイルを作り直して（1,610,612,746 バイト、15,985,522 行: 手順書のとおり）、保存後のファイルと 1 行ずつ
   比べると、**違うのは 2 行だけ**: 2 行目の名前（渡辺 → 津田義史、+6 バイト。打ったとおり）と、**54,489 行目の日時の
   セルが空になっていた（−19 バイト）**。ほかの 15,985,521 行は 1 バイトも違わない。つまり、打っていないセルが
   1 つ空になっていた。原因は、**IME を切り替えるキーを押しただけで、選んでいたセルが空になる**不具合だった:
   セルを選んで文字のキーを押すと、空の入力欄が開く（打った字がそこに入る）。IME の切り替えキー（半角/全角）も
   同じ扱いで欄を開くが、字は入らない。そのままほかのセルをクリックすると、「空」が値として書き込まれた。
   1,600 万行ではスクロールバーをわずかに動かすだけで 5 万行進むので、選んだまま忘れていたセルがそこにあった、
   と考えると合う（これは推測。ユーザーの操作の記録は無い）。実物の VS Code で再現し（日時のセルを選ぶ →
   切り替えキー → ほかのセルをクリック → 空になる）、**キーで開いた欄は、何か打たれるまでセルを変えない**ように
   直した（`typing.typed`）。打ってから消した場合は、今までどおり空になる（それは「空にする」と言っている）。
2. ~~macOS と Linux で一度も動かしていない。~~ **済み**: `ci.yml` が 3 つの OS でテストを走らせ、0.2.0 の前に緑になった（2026-12-14）。
3. **この日に入れた物を、画面で誰も見ていない。** テストは通っているが、補完の窓、クリックでのジャンプ、`join` の表、
   アイコン、先頭を先に見せる様子、保存の通知、メモリが戻ること、を人が見る必要がある。
   後半の分も同じ: MCP を尋ねる通知、文章・`page`・引用のプレビュー、**Lily# の楽譜（実物の Lily# とは未確認）**、
   JSON のログ（**UiPath の実物の実行ログで、本からは確かめた**。グリッドで開くところは、まだ人が見ていない）。

### 止めはしないが、出す前に

- スクリーンショット（`editors/vscode/media/` に置き、README から参照する）。
- `VSCE_PAT` をリポジトリのシークレットに入れる。
- 公開したら README の「Marketplace にはまだ無い」の 2 か所を直す（`docs/RELEASE.md`）。

### 分かっていて残しているもの

- 保存のあとのなめ直しは省いた（位置を計算で出す）。ここで書いたレコードが 16 MB 分を超えるとき（列の挿入・削除のあとなど）は、今までどおりなめ直す。
- 1,600 万行の並べ替えは 0.7〜4 秒（全部のコアで分担する。遅いのは、値がほとんど違う文字の列: 文字列を作る時間が残る）。
- `sort` と `where` は、その表が行ごとに計算する列でも書けるようにした（3.13）。行にまたがって計算する列（`cumsum`・`sum`…）では書けない（SR234）。
- 控えを変更分だけにしたので、控えを取ったあとにファイルがほかから書き換えられると、変更を戻せない（警告は出る）。
- 「読んでいるあいだの操作を断る」所と、変更分の控えから戻す流れは、実物の VS Code では試していない（部品のテストだけ）。
- `%LOCALAPPDATA%\Soro\mcp`（Claude Code に登録した MCP サーバーの置き場）は、拡張を消しても残る。
- Kakiwari の拡張は、サーバーの写しを消し合う不具合を同じ形で持っている（`editors/vscode/src/extension.ts` の
  706 行あたり）。Lily# は未確認で、調査の依頼を書いた（ユーザーの Downloads の
  `lilysharp-investigation-request-from-soro.md`）。

### ユーザーに聞いたままになっていること

- グリッドの「見出しなし」は、形だけ決めて作っていない（DESIGN 9 章の終わり。求められたら作る）。
- `total` を「同じ式を全部の行について」にするか。ピボットの掛け合わせの決まり。CSV 以外の出どころ（JSON の行は 3.24 で
  読めるようにした。日時の型は 3.25 で入れた）。
- **他社の拡張 6 つと同じ条件で測った（2026-12-06）。** 開くのは Soro が一番ではない（0.6 秒。3 つは 0.4 秒: Soro は
  その窓の最初のファイルでサーバーを起こす分）。並べ替え・絞り込み・保存は、開くのが一番速かった拡張の 6〜20 倍速い。
  メモリはその拡張のほうが少ない。README はこれに合わせた（売りは「開く」でなく「大きなファイルでも並べ替え・絞り込み・
  保存が 1 秒以内」。他社と並べた表は README に載せない: 名前を出さない比較は確かめようがない）。**他社の名前と細かい数字、測る道具は、リポジトリに置かない（ユーザーの決定）**: 手元の
  `C:\tmp\soro-bench`（`BENCH.md`・`results.jsonl`・`measure.js` など）にある。独自ライセンスの拡張は、コードを読まず、
  公開の資料と外からの操作だけで見た。サーバーは、フォルダに `.soro` か `.csv` があれば先に起こすことにした（2026-12-10 ユーザー決定、DESIGN §11.62）。
- 2026-12-09 に聞いた、プレビューで打つことの決まり 4 つ（打ったとおりに書く・列のメニュー・別の表から作った表・打った行を残す）は、2026-12-10 に決まって作った（DESIGN §11.62）。
- README と FEATURES の速さの表の「幅の広いファイル」の列は、2026-12-06 に測り直した（624 MB・20 万行 × 40 列を作り直した:
  `C:\tmp\soro-bench\wide_619.csv` と `wide.cs`。前の 619 MB のファイルは残っていなかった）。前の数字は、保存のあとの
  なめ直しを省く前・並べ替えを速くする前のもので、1.6 GB の列と食い違っていた。1.6 GB の列も同じ日に全部測り直した
  （ユーザーのファイルを C: に写して測り、写しは消した。`C:\tmp\soro-bench\long.cs`）。

### 2026-12-12: 16 回目のフィードバック（UiPath のログ 36,122 行）

フィードバックと本は Soro-Lab の `trials/r16_20261212-2102/`。

- **済み: A（長い 1 行の本文が消える）**: DESIGN §11.117。
- **済み: B（`runs` にほかのキーを 2 つ並べると遅い）と C（待ち時間と計算時間を分けて言う）**: DESIGN §11.118。`sum(… by …)` の同じ遅さも直した。
- **済み: D（SR110 の候補の抜け）と SR205 の文面（どの元に無いか）**: DESIGN §11.120。表とピボットの下の一覧の抜けも直した。
- **済み: 文法の 4（左端の `mask secrets`）**: DESIGN §11.121。伏せていなかった所（`value`・`explain`・所見・プレビューなど）も直した。
- **済み: 文法の 3（`col 版?`）**: DESIGN §11.122。合わせた表の `col 額 : 円` の型が黙って捨てられていたのも直した。
- **済み: 文法の 1（端の行の差）**: `gap` は作らず、`next(時刻) - 時刻` を端の行で空にした。DESIGN §11.123。2 と 5 は §11.112・§11.110 で一度決めているので、この報告で残っている文法はない。

### 2026-12-13: 17 回目のフィードバック（UiPath のログ、6 つの元）

フィードバックと本は Soro-Lab の `trials/r17_20261213-0136/`。全部 DESIGN §11.124。

- **済み: 不具合 1 と 1′（集計の中の窓が、組の外の行を読む）**: 狭めた所では、その行が表になる。ピボットの集計の中の窓と、名前のない集計は、組の行のもの。**既存の本の答えが変わる**（ピボットで `max(next(時刻) - 時刻)` や `count(where 金額 > avg(金額))` を書いていた本）。
- **済み: 不具合 2（`by` のない集計が `where` を無視）**: 集計だけの `show` は 1 行で答える。行の列と一緒なら行を並べ、集計は `where` の行のもの。
- **済み: 不具合 3（括弧の中の `where`）**、**改善 4（`shape()` がコードを残す）**、**5（`around` と `by`）**。
- **済み: 道具**: `left(x, 300)` を 300 文字まで見せる。`soro_proposeBook` の `text` は変わった表だけ行つきで返す。Windows イベントログの例を `TASKS_FOR_LLM.md` に足した（書き出して読めることを試した）。
- **作らなかった**: 範囲のリテラル `A .. B`。
- **速さは測った**（2026-12-13、DESIGN §11.124 の表）: 触っていない経路は変わらない。重くなる側（小さい組が多いピボットの「集計の中の集計」、組の多い問いの窓）は、覚え書きを組の行（`RowSet`）に持たせて、前の版とほぼ同じにした。`Soro.Bench` の通しは、続けて走らせると機械が遅くなっていき、前後を比べられなかった。比べるときは、触っていない経路を対照に入れて、短い実行を間を空けて交互に走らせる。
- **済み: 測る途中で見つけた、前からのこと**（DESIGN §11.125）: 問いが名前を出した列は、本が名前を出した列と同じに読むことにした（丸ごと 1 度、型も全部の行から。本は書き換えず、次の版を作ってそれが答える）。直す前は、16 MB を超えるファイルで、本が名前を出していない列（脇に置いた列、DESIGN の「大きなファイルと本」）を問いが読むと、
  - 型が文字になる。日時の列でも `max(t.時刻) - min(t.時刻)` は SR303「left is text」と言い、本に `col 時刻 : datetime` と書けばよいことは言わない。`soro_inspectFile` は同じ列を datetime と言う。
  - 1 セルずつディスクから読む。組の行がファイルの中に散らばる問い（`t show max(len(文)) by 番`、20 万行・2 万組）は 135 秒かかった（本に列の名前を書くと 1 秒台）。`by jobId` の問いがこの形。
- 報告は、ガイドの例が同じログだったので良い点を割り引くように言っている。別の種類のログ（Web サーバー、DB、アプリのログ）で試す回が要る。
- **MCP の roots は廃止予定**（仕様 2026-07-28、SEP-2577。代わりは示されていない）。`soro_proposeBook` と `soro_export` の「クライアントのフォルダの外には書かない」見張り（`BookTools.OutsideRoots`）は roots で動いているので、警告 MCP9005 はその 1 か所だけで止めて、見張りは残した。SDK が roots を消すとここがコンパイルできなくなる。そのときに、見張りを何で決めるか（サーバーの設定など）を決める。

### 2026-12-13: 18 回目のフィードバック（UiPath のログ、`format` と組の値）

フィードバックと本は Soro-Lab の `trials/r18_20261213-0855/`。全部 DESIGN §11.126。

- **済み: 1（`format` に同じ名前を 2 度書くと、黙って値がつながる）**: 同じ名前は `datetime` と `zone` の組だけ。ほかは読めないと言う。**`{_}`** は、読むが列にしない所。**既存の本で読めなくなるもの**: `format` に同じ名前を 2 度書いていた本（値がつながった列を持っていた本）。
- **済み: 2（組の値を 1 つ取る）**: **`only(列)`**（1 つならその値、2 つ以上は SR307 で値と行を言う）、**`first(列)`・`last(列)`**（行の順。`sort 列` も書ける）。`first(表 where …)` は今までどおり行。
- **済み: 3（問いの中の `#SR…` に理由）**: 答えの下に、誤りごとに 1 行。
- **済み: 4（問いに列を足す）**: `表 col 名前 = 式, … show … where … by …`。本の `col` と同じもの（本は変えず、行を足した次の版が答える。§11.125 と同じ作り）。答えの終わりに、本に書く行を添える。
- **済み: 6（`sort` のない `by`）**: `count()` を見せていれば、その多い順。**答えが変わる問い**: `count()` を 2 つめ以降に書いて `sort` を書かない問い。
- **済み: 道具**: `mark` や `value` を足したとき、その名前を言う表だけを行つきで返す（`mark at …` はどの表も返さない）。`soro_inspectFile`（と `soro inspect`）にパターン（`Logs/*_Execution.log`）。「Not looked through …」は、`firstLine(列) has …` だけの問いでは 1 行目が切れた行だけ。列がないとき、その列を持つ「この表から作った表」を言う。
- **作らなかった**: `any(表 where …)`（`count(…) > 0` で書ける）。`[{_}]*` は報告も求めていない（§11.110 で見送り済み）。
- **後から直した**: 並べ替えたピボットで `first(p.列)` と `first(p).列` が別の値だった（前者は組ができた順、後者は `sort` の順）。どちらも、ピボットが並べる行（`sort`・`top`）を、その順で読む。
- **速さは測っていない**。今までの集計の経路は変えていない（新しい名前のときだけ別の枝）。測るなら、機械が静かなときに。
- **フィードバックの本はまだ `max(版)`**（ピボット `UserHost稼働` と `タイムアウト区間` の `col 版数`）。`only(版)` に書き換えると、版が混ざった区間が SR307 で出る。本は書いたセッションのものなので、触っていない。
- 手引き（`GUIDE_FOR_LLM.md`・`TASKS_FOR_LLM.md`）と `soro_query`・`soro_inspectFile` の説明を直した。MCP サーバーに埋め込むので、**作り直して入れ直すまで、AI には古い手引きが見える**。VS Code の色付け（`only`・`countDistinct`）も VSIX の作り直しが要る。

### 2026-12-13: 19 回目のフィードバック（UiPath のログ、黙って通る間違い）

フィードバックは `~\Downloads\soro-feedback.md`、本は同じ場所の `uipath-logs.soro`。全部 DESIGN §11.127。

- **済み: 1（列の式を通した `has` も「Not looked through」を言う）**: 本の列、問いの `col`、ピボットの列、作った表を通した列。切れた行を「不明」にすることは作らなかった。
- **済み: 2（文章の `{{ }}` の誤りを所見に）**: SR257（警告、行つき）。組み立てた文章の分だけ出る（`soro_readBook`・`soro_proposeBook` は全部）。エディタの波線には入れていない。
- **済み: 3（表と同じ名前の列）**: ガイドが古かった（許すことにしていた。§11.106）。`sum(量.量)` が外から書けない不具合を直した。別の表の行の上では、SR209 が「列として読んだ」と言う。
- **済み: 4（`format` がどの行にも合わない）**: SR256（誤り）1 件。**本は書かれなくなる**（SR2xx）。`[{タグ}]*`・`+` は `format` を読む所で断る（4 回目の見送りは変えず、黙って文字になるのを塞いだ）。
- **済み: B（`show` の名前で行を並べる）**、**C（問いの `having`）**、**E（`lineCount()`）**。
- **`having` は、§11.95 の「`having` は無い」を変えた**。問いだけ。本の文法には入れていない。語を `keep` でなく `having` にしたのは、並びを SQL に合わせているため。ユーザーにはまだ見せていない: 戻すなら `GroupParts`・`Grouped` と `ExprParser.OtherWays` の文面。
- **作らなかった**: A（`within robot`）。ガイドに書ける形を載せた（`value 記録の初日 = min(robot.時刻).date` と `if(日 < 記録の初日, empty, …)`）。D（`[{タグ}]*`）。`mask secrets` の `id=`。
- **済み: 道具**: 変わらなかったページは、表が変わっても「as it was」。変わった表を式で読む表も、変わった表に入れる。
- **速さは測っていない**。触ったのは、問いの前後（`CutIn`、`having`、`sort`）と、表を読んだ後の 1 度の見分け（SR256）。セルを計算する経路では、`EvalPath` の最後の輪に、SR209 になったときだけ入る枝が増えた。
- 手引き（`GUIDE_FOR_LLM.md`・`TASKS_FOR_LLM.md`）と `soro_query` の説明を直した。**MCP サーバーを作り直して入れ直すまで、AI には古い手引きが見える**。VS Code の色付け（`lineCount`）も VSIX の作り直しが要る。

### 2026-12-13: 19 回目の残り（自分で挙げて、ユーザー「順に直して」）

全部 DESIGN §11.128。

- **済み: ページの引用も「見ていない所」を言う**（SR258、情報、行つき。本文には足さない）。
- **済み: 一部の行しか読まない `format`**（SR259、警告）: 上の行に付いた行が日付と時刻で始まるとき。入れ子のログでは誤って出うる。
- **済み: SR256 をレコードから見分ける**（列に型を書いた本でも出る）。列が 1 つの `pattern` は今も見分けない。
- **済み: SR257・SR258 を `Variants.All` に**（CLI・プレビュー・エディタ）。エディタは、プレビューを送った後にもう一度診断を送る（サーバーはプレビューのモデルを計算のたびに作るので、波線はいつも出る。LSP のテストあり。実物の VS Code の画面では見ていない）。
- **済み: SR259 を時刻だけで始まるログにも**（`day fileDate()` と `{…:time}`。Studio のログの形）。
- **済み（前からの不具合）: ファイルを読む表に `where`・`sort`・`top` を書くと、`rest`・`day`・`level`・`zone` が読む側に渡らなかった**。**答えが変わる本**: そういう表を持っていた本（時刻に日付が付き、レベルが揃い、`rest` の列が埋まる）。
- **確かめた**: `lineCount()` の書き出しを Excel で（8 個の数式が一致）。ガイドの例 2 つをそのままの形で。
- **済み: SR301 に、元の名前を付けた集計が誰の行かを添える**、**`lineCount()` の端**、**ページの中の `by` の問い**（`having` も）。
- 引用の答えは `Answer(Text, Unanswered)`。「⚠ 」で始まるかで見分けるのはやめた。

### 2026-12-13: 19 回目の残りの残り（選択肢を示して、ユーザー「お勧めの順で進めて」）

全部 DESIGN §11.129。

- **済み: 読めた行は、ログから CSV を作るときに数える**（`PatternRows.LinesRead`、作った CSV の隣の `.read`）。SR256 は列の数によらず出る。SR259 は全部の行を見て、文面は「N lines … at FILE:LINE」。本を読むたびの走査は消えた。
- **`MadeFiles.Version` が 3 になった**: 入れ直した後の最初の 1 回は、ログを全部読み直す。
- **済み: 切れた列を探す本の行に SR258**（`col`・`where`・`check`・`mark`・`cell`・`value`）。
- **済み（見つけた不具合）**: `not has` を探していると見なしていなかった。問いの `col` に情報の所見が付くと断っていた。
- **未定のまま**: 切れた行に当たったときだけファイルから全文を読む案（根本の解決。測ってから別件で設計）。
- `ExportedTests.A_file_Soro_wrote_is_written_over…` が全テストの中で 1 度だけ落ちた。再現せず、原因不明。

### 2026-12-13: 20 回目のフィードバック（UiPath のログ、答えの長さ）

Soro-Lab の `trials/r20_20261213-1124`（本・フィードバック・依頼と答え）。全部 DESIGN §11.130。

- **済み: SR258 の後始末**。1 行目だけの検索（`firstLine` をどこに書いても、1 行目から作った列を通しても）には言わない。同じ注意は 1 件にまとめて行番号を並べる。§11.129 の「行ごとに出す」は、20 回繰り返されて読み飛ばされた。
- **済み: `soro_proposeBook` は直した所だけ**。行だけ変わったページは新しい行だけ。所見は、前に書いたときから増えたものと消えたものだけ（このプロセスが前に書いた本のとき）。
- **済み: レベルは重さの順**（`重さ >= "Warn"`、`across 重さ`、`sort`、`max`）。**§11.112 の「断って `in (…)` と書かせる」を変えた**。Excel へは値で書く。**答えが変わる本**: レベルで並べていた表とピボット。
- **済み: `show` の `at`**（問いでも引用でも）、**引用の 1 秒未満は `41ms`**。
- **ガイドだけ**: 「この行のあと最初の…」は `first(… and 時刻 > 開始)` ですでに書けた。TASKS に例。ログの節の頭に 8 行の手順。
- **作らなかった**: 引用の短い書式、引数なしの `shape()`、`first(… after 行)`、問いの前置きを 2 問目から縮めること、引用での `around`・`marked`。
- e2e 46 項目はこの回の後に走らせて通った。

### 2026-12-13: 21 回目のフィードバック（UiPath のログ、手で書かれる数）

Soro-Lab の `trials/r21_20261213-1155`。全部 DESIGN §11.131。

- **済み: 引用の既定の書式**。長さは `5min 24s`・`6d 14h`（大きい 2 つ、丸め）。時刻は左端の `times "MM-dd HH:mm:ss"`。文の中の 1 つの値だけ。**既存のページの見え方が変わる**（1 秒以上の長さを引いていた所）。
- **済み: `first(… after 印)`・`last(… before 開始)`**。§11.130 でガイドに載せた形（`and 時刻 > …`）は、読まれたうえで「長い」と言われ、行番号が手で写された。
- **済み: `every` と `across`**。広げた列ごとに、最初の行の日から最後の行の日まで。外は空。**答えが変わる本**がある。Excel へは値。
- **済み: `by` の後の `where` を行の条件として読む**（§11.113 を変えた）。集計や見せる名前を書いたものは断って `having` を言う。
- **済み: 前置きを 1 行に**、**SR260（手で書いた時刻）**、**ファイルの表は 3 行**、**「combinations」を言わない**、**`inspectFile` に書ける場所**、**`tasks:logs`**。
- **始まりと終わりの対**（DESIGN §11.132）: 案（`pair` ブロック）を見せ、ユーザーが選択肢 C に決めた。**ブロックは作っていない**。入れたのは、いまある文法での書き方（始まりの行に `next(時刻 where 終わり by id)`）を `soro_inspectFile` が書き出すことと、ガイドの手順。**次の試用で「終わらないジョブ」がまだピボットと手書きになるなら、`pair` を作る**（案は §11.132 にある）。
- **直した不具合**: §11.131 の `after` で、基準の列が探す側の表にも同じ名前であると、全部の行に同じ答えが出ていた。

### 2026-12-13: 22 回目のフィードバック（UiPath のログ、断られずに違う答え）

Soro-Lab の `trials/r22_20261213-1223`。全部 DESIGN §11.133。

- **§11.132 の結果: `pair` は作らない**。セッションは `inspectFile` の行をそのまま写して「終わらないジョブ」を書き、手で書いた時刻はなかった。
- **済み: SR261**（同じ時間帯に書かれたファイルを続けて読む表は、時刻の順でない。`sort 時刻` を書くよう言う）。1 つのファイルの中の前後には出さない。
- **済み: `after … within 2min`**。**見つからなかった行の列からの差は空**（`first`・`last` と、それを持つ列・値。データの参照の列が空なのは今までどおり知らせる）。
- **済み: 日付・時刻・`runs` のキーの問いは、キーの順**（`sort` も `top` もないとき）。
- **済み: キーのない表の行は場所で見せる**（`row 4` → `Robot.log:4`）、**数字だけの `has` に一言**、**`shape()` が HTTP の状態を残す**（組が分かれる本がある）、**引用した表にも `times` と長さの短い形**。
- **済み: `soro_proposeBook`** は、変わらなかった表を 1 行にまとめる。列の多いファイルの表は名前だけ。
- **未着手（案を作る約束）: `accept SRxxx "理由"`**。**未着手: TASKS の書き直し**（規則と例を先に、逸話を後ろに。2 回続けて言われた）。

### 2026-12-13: 切れた行を、探すときにファイルから全部読む（DESIGN §11.134）

ユーザーの方針（§0 の 4）を受けて、手間を理由に見送っていたものを判断し直した最初のもの。

- **済み: 列そのものを探す・終わりまで読むもの（`has`・`ends`・`match`・`exception`・`firstLine`・`len`・`right`）は、切れたセルをファイルから全部読む**。「Not looked through」と SR258 は、セルから作った別の文字（`lower(内容)`・`shape(内容)`・`body(内容)`）を探すときだけ。
- **SR255 は消した**。`accept` の案は作らない（黙らせたかった所見がなくなった）。
- **答えが変わる本**: 切れた先の文字を探していた式（見つかるようになる）、`len(内容)`。
- 速さは実物で 1 回ずつ見ただけ（26,893 行を読んで +0.1 秒ほど）。静かな窓での測定に入れる。
- **判断し直して、これから作るもの**（手間を理由に見送っていた）:
  1. **済み（§11.135）**: 始まりと終わりの対の `pair` ブロック。`inspectFile` はそれを書き出し、ガイドの書き方も 1 つにした。残り: 終わりの行のほかの列を読む書き方（`終了.列`）、大きなファイルでの速さ。
  2. **既定にした（2026-12-13、§11.152）**: 測って差が無かった（5% 以内）。`SORO_IN_TIME` と `Workbook.InTime` は消した。以下は入れる前の記録。（前の状態: `SORO_IN_TIME=1` で試せる。既定にするのは、静かな窓で速さを測ってから（測るもの: 重なる大きなログでの `prev`・`next`、ログが伸びたときの読み足し）。入れたら SR261 と §11.136 の文言、ガイドの `sort 時刻` の勧めを直す。以下は相談時の記録（§11.136）: 同じ時間帯に書かれたファイルを、既定で時刻の順に合わせて読む。§11.47（ユーザー決定: ファイルの表の計算列はファイルの順）に触れるので、作っていない。見つけた穴（`sort` を書いても、その表の `prev`・`next` はファイルの順）は SR261 で言うようにした。
  3. **済み（§11.137）**: ページの引用での `around`・`marked`。
  4. **済み（§11.138）**: TASKS のログの節の書き直し（規則と例を先に、逸話は「Logs: what went wrong for others」へ）。
  5. 輪郭で読む大きなファイルでも、SR261 と対の検出を見る。
- **ユーザーに案を見せるもの**（製品の向き）: SQLite の `.db` を読むこと（新しい依存）。どの試用も `.db` を飛ばしている。

### 2026-12-13: 23 回目の試用（DESIGN §11.140）

- **済み**: `around 表.列 where 条件`、`text(長さ, …)` の丸めと余白の `spans "d日h時間m分s秒"`、`.db`（LiteDB・バイナリ）を 1 行で言う、切るだけの式の見出しは列の名前、キーのない表の行を場所で言う。
- **答えが変わる本**: `text(長さ, "d日h時間")` は丸める（6日13時間 → 6日14時間）。
- **済み（§11.141）**: `soro_proposeBook` の `show: "findings"`、作った本を VS Code に開く（`SORO_NO_OPEN=1` で止める）、`inspectFile` のタグの値の例。
- **済み**: ガイド `write` の 3 章の書き直し（1 行 1 文の表＋3.1〜3.9 の節）。
- **済み（§11.142）**: ピボットの `col … of 源`、`pair` の `end.列`。r23 の指摘はこれで全部。

### 2026-12-13: 24 回目の試用（DESIGN §11.143）

- **済み**: MCP が断っていた `around (表 where 条件).列`（検査の道の入れ忘れ）、`has any`・`has all` と SR263、`行.time` と表の `time 列`、`pair` から作った表の列、`shape` の `'<path>'`、表の下の `around`。
- **やめたもの**: 括弧のない `around 表.列 where 条件`（§11.140）。
- **答えが変わる本**: `shape` でまとめている所（引用符の中のパスが `<path>` に）。
- **覚えておくこと**: 問いの文法を足したら `Workbook.Unreadable` も通す。テストの問いは `Unreadable(q) ?? wb.Query(q)` で尋ねる。
- **次に**: `soro_query` の `around` の、時刻ごとの行の上限。

### 2026-12-13: 25 回目の試用（DESIGN §11.144）

- **済み**: 誤りの文 3 つ（SR211 に `first`・`last`、左端の `mark 列 = …` の SR203・SR254）、`spans` が .NET 風の引用符を受ける、`around` の答えに「時刻ごとに先頭 N 行」、ガイドの追記（ピボットの行の名前は `value`、`first`・`last` の 2 つの意味、`runs` の隙間）。
- **足さなかったもの**: キーのない表の `T[2]`（位置で行を指す）。行は「何であるか」で指す、を保つ。

### 2026-12-13: r25 の機能の提案（DESIGN §11.145）

- **済み**: `表 overview`（誰がいつ書いたか、ふだんの間隔と沈黙、レベル、多い型）。TASKS の手順 3 はこれから始める。
- **済み（§11.146）**: ページの `{{ check 式 }}`・`{{ check "ラベル" }}`（✓・✗、✗ は SR264）。
- **済み（§11.147）**: `soro_inspectFile` にフォルダを渡すと、種類ごとの表・`全体`・`pair` の入った本の下書きを返す（少しのファイルで読んで確かめてある）。フォルダ → 下書き → `全体 overview` の 2 手で、今日の試用の結論に着く。
- **済み（§11.148）**: 当てられる行の形を広げた（時刻の後ろの区切り、任意の書き方の時刻 `{時刻:datetime 書式}`、時刻のないレベルの行、引用符の中は拡張子を問わずファイル）。この PC の UiPath 以外の実物（VS Code、DISM、CBS 285 MB、NetSetup、npm）で、フォルダ → 下書き → overview が通る。実物で試せていない形: syslog、Web サーバーのアクセスログ、log4j（合成のテストだけ）。以下は直す前の記録:
- （直す前） `format` を当てる所が知っている行の形を広げる。この PC の実物で、VS Code のログ（152 ファイル）は下書きも overview も通るが、DISM・CBS の形（`時刻, Info  DISM  …`）、月/日/年の時刻（`09/11/2026 09:16:23:842`）、時刻のない行（npm の `0 verbose …`）は読めない（§11.147 の表）。
- **ユーザーが決める**: `.db`（LiteDB・SQLite）を読むか（F6）。
- **測ってから**: 大きなファイルで、時刻の範囲外のファイルを読み飛ばす（F7）。
- **見送り**: テンプレート抽出の `template()`（F4。`shape` が今日 `<path>` を覚えた。まだ割れるなら次に）。

### 2026-12-13: 26 回目の試用（Steam のログ。DESIGN §11.149）

- **済み**: 書式付きの時刻の後の `{時刻:zone}`、読めない format は誤り 1 件だけ、**合わせた表での zone の換算**（ユーザーが了解）、`from "*.txt" except …`、フォルダの下書き（52 表 → 5 表、当てられないものは表にしない、名前、`col 重さ?`）、Chromium と曜日つきの時刻の format、レベルは 9 割以上の行にあるときだけ、overview が空の多い列で分けない、**ページが表の後ろにある・ない本に、書いたときに言う**（ユーザーの指摘）。
- **済み（§11.150）**: プレビューで、タブが 8 個を超える本に全部のタブの一覧（左端の「≡ N」）。**見た目と操作は未確認**（e2e は画面の中を見ない）。ユーザーに見てもらう。
- **済み（§11.151）**: 壊れたバイトが少しあるファイルを UTF-8 のまま読む（作ったファイルの版を 4 に）、`min((T where …).列)`。ピボットの `rows` の名前は `where` で前から使えた（ガイドに書いた）。`zone local (+09:00)` の表示も済み。r26 の指摘はこれで全部。
- **済み（§11.152）**: 時刻順の読み方を既定にした（測って差なし）。**済み（§11.153、r27 = Panther）**: `format` の幅つきの欄 `{発信:6}`・`{重さ:level 21}`（inspectFile も出す）、`pattern` の `(?<重さ:level>…)`、`first` の条件の順は自由、マークと同じ名前の列、ページの check の数、フォルダーの読めないファイル・写しのファイル、切れた行の読み直しの不具合。**しなかったこと**: `(?<n:int>…)`（型は値から読む）、`by`・`sort` の順の自由化、`@開始` の印。
- **済み（§11.154、r28 = setupapi）**: Shift_JIS のファイルの切れた行を読み直す（黙って空になっていた。不具合）、SR265（読み直せないファイル）、SR266（1 つのファイルで全部空の列）、節のログ `begin`／`find`／`end`（inspectFile とフォルダーの下書きも出す）、`matchAll`・`matchCount`・`leftOf`・`rightOf`、`where at = …`。**しなかったこと**: `encoding` の指定（見分けが外れた例がまだ無い。断りの文で「ファイルから見分ける」と言う）、`find` の中の `(…)?`。**気づき**: 2 バイト文字のファイルでは、行末で切れた文字が改行を呑む。`at` の行番号はそのぶんエディターとずれる（読み直しは合わせてある）。
- **済み（§11.155、r29 = r28 の機能を初めて使った回）**: `at` が表と同じ符号化で読む（不具合）、`TABLE at FILE:LINE lines "REGEX"`／`lines N..M`（行番号つき）と長い行の上限（24,000 文字）、SR267（パターンがどの行でも何も見つけない。`\\w` を名指し）、`find` の `({コード})?`（inspectFile も出す）、節のログの `overview`（書き手はファイル、種類は題）、`shape` は空白の並びを 1 つに、`edits` で足した `page` は表の前へ。**しなかったこと**: `{コード:hex}`（数にすると `0x103` が 259 と出る。16 進で見せる形を決めてから）、`linesOf(本文 where …)`（`matchAll(本文, "^!!!.*")` と `at … lines` で足りる）、`writer`／`kind` の指定（節の表は自動で決める）。
- **済み（§11.156、r30）**: `内容 line has all (…)`（同じ 1 行に）、`series()`（交代するログを 1 つの書き手に）、節の表の行は `内容`（**`本文` から改名。r28〜r30 の本は `本文` を `内容` に直す必要がある**）、フォルダーの下書きは節のログを 1 つの表に（コードの括弧・`目印行`・`元 = series()` つき）、`shape` は `_` の後ろの 16 進の ID を `<hex>` に、合わせた表の `overview` も節向けに。**しなかったこと**: `level worst`（`目印行` と `状態` で書ける）、`like`（下書きが 1 表になれば要らない）、ページごとの時刻の形（`times` がある）。
- **済み（§11.157、r31）**: 節の中の行を行として読む（同じファイルを `lines "^!!!"`＋`format` で読む表に、`rowOf(節).題`。3 回目の要望）、`level "^!!!" Error, "^!\s" Warn`（節の重さ）、どの集計でも `after`／`before`／`within`、`first(表 … sort 列 desc)`、`leftOfLast`・`rightOfLast`、`\\` の注は「何も見つけないとき・`\\w` の類だけ」に（`[^\\]` は正しい式だった）。下書きは `目印行`・`弱い目印行` と「行の表」を出す。**しなかったこと**: `during`（`after X before X.終了` で書ける）、`winerror()`、`\\` の問いを断ること（`\\` は `\` の文字を探す正しい書き方）。
- **済み（§11.158、r32）**: `begin` が読まない節を SR259 で言う（黙って消えていた）、区切り（` - `）の前の欄は区切りまで読む、`hex(コード) = 0x103`（16 進の数の書き方と関数。3 回目の要望）、成り立たない主張は `✗ (… is 3)` と値つき。ガイド: 真偽の列（`col 失敗 = 状態 = "FAILURE"`）、ピボットのマスをキーで、`.date`。**しなかったこと**: `argmax` の別名（`first(表 sort 列 desc)` がある。書き方は 1 つ）、`shape` のパスの数字の段、✓ のホバー。
- **済み（§11.159、r33）**: `by` が `show` の付けた名前を読む、`above("PATTERN")`（行の上のいちばん近い見出し、節の中で）、`table 行 from 節 lines "^!!!"`（親の列をすべて引き継ぐ。下書きもこの形）、`at FILE:LINE context N`、広すぎた `lines "a|b|c"` の内訳。**しなかったこと**: `longestGap()`（`next(時刻 by 元) - 時刻` で書ける。1 回だけの要望）。**未確認**: 交代したファイル（`setupapi.dev.20260920_….log`）に古い日付の節がある件（試用の疑問。ログがそう書いているのか読み方かは見ていない）。
- **済み（§11.160、r34）**: `by 月 = 時刻.month` が年をまたぐ行をまとめるとき、問いの答えが言う（`.day` も）。`{{ check … show }}` は値と印を一緒に（`0 ✓`）。ガイド: 条件の列で `first`／`last`／`count` を 1 つの条件に、`.yearMonth`、表の `sort` の順が `first`／`last` の順、`"…"` の中の `\` は文字のまま、`leftOf` ほか。**しなかったこと**: 行の集まりへの `mark`（条件の列で書ける）、本のピボットの `rows 月 = 時刻.month` への指摘（問いだけに入れた）、本の置き場所の提案、ページの主張に check が無い文を数えること。
- **済み（§11.161・§11.162）**: ログの手引きのチャート（所見が「いつ・どこに集まるか」なら 1 つ、行なら描かない。「必ず 1 つ」とは書かない）。ページにチャートを置く（`{{ チャート名 }}`。プレビューがその場に描き、読み返すと「chart: 名前」と数字の表）。**見た目は試験台（`test/book-harness.html`＋ブラウザー）で私が見て確かめた**: 明暗の両テーマ、名前でタブへ、戻って描き直し。実物の VS Code ではユーザーの確認待ち。一覧のボタンは「タブが幅に収まらないとき」に出す（個数の決めごとは消した）。
- **済み（§11.163、r35 = setupapi と Edge Update）**: `bracket(内容, N)`（N 番目の `[ ]` の中身。提案の `{引数:brackets}` は、値に「並び」が要るので関数に）、下書きが角かっこの続きを言う、SR268（ページに手で書いた数。情報）、行の表の下書きに注 2 行（`時刻` は節のもの、`above` の書き方）、節の `overview` に `days`、`lines "A|B|C"` の内訳を 50 行超で。**手引きの書き忘れを埋めた**: `{{ check … show }}`（§11.160）と `{{ check "ラベル" }}`（§11.146）、`countDistinct`、`above` の捕獲が `tasks:logs` に無く、試用が「作ってほしい」と言ってきた。**機能を入れたら、試用が読む `tasks:logs` に載せたかを確かめる**。**しなかったこと**: 行の表の列の名前を変える（`節.時刻`）、節の表の `内容` の見せ方。**未確認**: MCP 経由、VSIX の色付け、英語のページでの SR268 の出すぎ。
- **済み（§11.164、r36 = setupapi と Edge Update）**: `first(表 where … by 列)`・`last(…)`（この行と同じ値を持つ行。`this.` は作らない）、自分自身との比較（`A = A`）は読むときに断って `by` を言う、`{{ check … show "件" }}`（`0 件 ✓`）、時刻の列を丸ごと引いたときの SR207 の文面、フォルダーの下書き（角かっこの注が 2 行重なる不具合、`above` の例をそのログの見出しから）。手引き: ID に名前を付ける 2 つの書き方、`where` の中の名前の決まり、期間の書き方、ページの引用に `by`・`top`。**しなかったこと**: `case`（並べる `if` がある）、`range()`、`winerror()`（2 回目。3 回目で範囲を決めて作る）。**残っている穴**: 同じ表の中で、等しい・時刻の前後以外の比べ方で外の行を指す書き方。**未確認**: MCP 経由、大きな表での `first(… by …)` の速さ。
- **済み（§11.165、r37 = setupapi と Claude Code の `history.jsonl`。ログでない JSON の行の最初の回）**: Unix 時刻（`col timestamp : datetime unixms`／`unix`、式では `datetime(n, "unixms")`。表・本の `zone` の時計で言い、無ければ UTC と SR269。秒とミリ秒の取り違えは断る。inspectFile が見分けて下書きに入れる）、`日付.week`（その週の月曜）と `rows 週 = 時刻.week every week`、`mod(n, by)`、`secret(TEXT)`（秘密らしいものの種類。行を中身で指す）、番号だけ違う列の一族を 1 つに（inspectFile の答えが 24 KB → 2 KB、下書きに `hide pastedContents__*`、`not shown:` も畳む）、節のログの下書きに `level` の行、`by` の列が全部空のときの一言、つながった 2 つのパス。手引き: 語の表で名前を付ける形（`first(話題表 where 入力 has 語).話題`）を入れ子の `if` より先に。**しなかったこと**: 型の名前としての `: unixms`、`時刻.date every week`、`語 : list`、`format` の中の `{時刻:datetime unixms}`（求められていない。作り方は §11.165）。**未確認**: MCP 経由、VSIX（色付け・補完）、e2e は走らせていない、夏時間のある地域の `zone local`。**試用はまだ「ログでないデータ」を 1 回だけ**: 次も別の種類（アプリの書き出し、Web サーバーのアクセスログ）で。
- **済み（§11.166、r38 = setupapi と Steinberg のログ）**: **本に書いた空白は、どの種類の空白にも当たる**（U+00A0・U+3000 など。`has`・`starts`・`ends`・`leftOf`・`rightOf`・`replace`・パターン全部。`=` は書かれたとおりで、空白の種類だけ違うセルは SR303 で言う。`soro_inspectFile` が何行にあるかを言う。作ったファイルの版は 5）、`leftOf`・`rightOf` の区切りがどの行にも無いときの SR267、**`find(文字, "書式")`**（`format` の読み方で文字の一部を取る。列は 1 つ）、**名前つきのフォルダ**（`folder 名前 "道"`、`from 名前 "ファイル"`）、**check の名前**（`check 名前 "表示名" 式`、`{{ check 名前 }}`。§11.88 で決めてあった形）、数字で始まる名前の文面。手引き: `from 表 lines "…"`＋`format` は節の表に限らない、`lines` はいつも「パターンが見つける行」。**しなかったこと**: `leftOf` が空を返すこと（既存の本の答えが変わる）、`lines` の語を分けること、1 行で 2 列の `col a, b = …`、`like`、答えの表で空白を記号に描くこと。**残り**: 言語サーバーの補完と Ctrl+クリックは名前つきのフォルダを知らない。**未確認**: MCP 経由、VSIX（色付け `find`）、e2e は走らせていない、速さ。
- **済み（§11.167、r39 = UiPath、`tasks:logs` だけ）**: **`during 行`**（対の行の間。終わらなかった行は、対の次の行が始まるまで。最後なら終わりなし。対の列の中では `during 対の名前`。3 回目の要望）、`around` の答えで続けて並ぶ似た行を 1 行に（`Studio.log:60 ×9`）、対とそこから作った表の SR211 の文面（`key` を言わない、場所の例は実物）。**手引きの誤りを直した**: 「`before` が空なら終わりなし」（§11.140）は実装と違っていた。空の `before` は何も当てない（変えない）。`spans` が `tasks:logs` に無かった（足した）。**しなかったこと**: 対から作った表が `by` をキーに持つこと（`by` は 1 行に決まらない）、`around … each N`。**`any(表 where …)`・`all(表 where …, 主張)`**（§11.168。「どれも」「1 つもない」の check。ユーザー「パフォーマンス劣化がなければ入れて」。読むときに `count` へ直すので計算の経路は増えない。外れた `all` は何行で・最初はどこかを言う）。`has none` は `not has any (…)`、区間が 1 つの列は `hide 区間` で今も書ける（後のほうを手引きに足した）。**未確認**: MCP 経由、補完、e2e、速さ、使い回しで `Starts` の覚えが古くならないか。
- **済み（§11.169、r40 = UiPath、`tasks:logs` だけ）**: **沈黙を本の行に**（`pair` の下に `gap 前 to 後 over usual`／`over 10min`。`start`・`end` の代わり。その `by` の次の行までが長い行 1 つにつき 1 行で、`during`・`end.列`・`around 沈黙.後` がそのまま効く。`over usual` は `overview` と同じ基準で、`overview` がその `pair` を書き出す）、**読んでいない本を `text` で置き換えない**（`soro_proposeBook` が断り、`replace: true` で書く。読んだ = `soro_readBook`・`soro_query`・`soro_explain`・自分で書いた。人が後から直した本も 1 度断る）、`SR212` に書き直した式そのもの（`max(表 where …)` → `max(表.時刻 where …)`）、`SR268` は「1 行もない」を数えない。**直した前からの不具合**: `sort` が長さ（timespan）を文字の順で並べていた（**答えが変わる本**: 10 時間以上の長さで並べていた表）。**しなかったこと**: `max(表 where …)` が時刻の列を取ること、`show "行" zero "なし"`（`show` を書かなければ「…もない ✓」）、ページの `around` の既定の列を絞ること、ピボットの同名の列の知らせ。**未確認**: MCP 経由、VSIX（`gap` の色付けと補完）、e2e、速さ、`gap` の対の Excel への書き出し。
- **済み（§11.170、r41 = UiPath、`tasks:logs` だけ、以前の本を見ない回）**: **問いの行に `after`・`before`・`during`**（`robot show 時刻, 内容 after 再起動 before 起動失敗`。条件の終わりにも書け、本の表とピボットの `where` でも同じ: `where 重さ >= "Warn" during 途絶`）、**場所を時刻の所に**（`全体 around Robot0.log:37245 within 30s`、問いの `after Robot0.log:37245`、式では `after "Robot0.log:37245"`）、**`during 行 to next`**（終わったかによらず、対の次の始まりまで）、**SR270**（ページに手で書いた長さ `21 秒`・`約 5 分`・`19s`。情報）、`[robot-request-id={要求ID}]?`（始まりの文字でタグを読む。下書きは、その場所のタグが全部そう始まるときだけ使う）、フォルダの下書きの `zone +09:00`（一部の元だけがゾーンを書くとき）。**変わること**: SR268 が、空白なしで書いた数（`更新は5回`）も言う。手引き: 版が変わった行（`prev(版 by 発信)`）、`gap` の対の `時刻` = `前`。**しなかったこと**: `A .. B` の範囲（`after A before B` と 2 通り）、`changed()`（`prev` で書ける）、日付の断片 `11-10` の検出（`3-4 回` と区別できない）、`marked`・`during` が場所を取ること。**未確認**: MCP 経由、VSIX（`to next` の色付け、補完）、e2e は走らせていない、速さ、Excel への書き出し、英語のページでの SR270。
- **済み（§11.171、r42 = UiPath、`tasks:logs` だけ、以前の本を見ない回）**: **行キーが 2 つ以上のピボットの「行のない組み合わせ」は、行として読む所のどこでも行でない**（名前で指した集計 `count(P)`・`min(P.n)`・`all(P, …)`、ピボットから作る表とピボット、Excel のシート。**§3.35 の「式では全組み合わせのまま」を変えた**。報告の `all(稼働 where …, count(全体 before 開始) > 0)` が偽だったのはこれで、名前の読み方（報告の見立て）ではなかった。キーで指す `P["a", 2].n` は今までどおり 0、`sort`・`top` も今までどおり）、**1 つの値になる `show` はページの文の中に値として**（`約 {{ robot show median(next(時刻) - 時刻) where 接続失敗 }} おきに`。1 セルの表だった）、SR271（印と同じ名前の列。情報）、一重引用符の誤りの文に書かれた文字そのもの、SR270 と手引きに「しきい値は `value`」。**直した前からの不具合**: Excel の `count(表)` が `ROWS(表)` で `#NAME?`（`ROWS(表[])`）。**答えが変わる本**: そういうピボットを名前で集計していた本・そこから表を作っていた本、1 つの値の `show` を引いていたページ。**しなかったこと**: `this.開始`（2 回目。今回の実例は名前の読み方の問題ではなかった。§11.164 の穴は残る）、`all(… holds …)`・`:`、`{{ check 名.しきい値 }}`、下書きの `[robot-request-id={要求ID}]?`（条件に当たらなかった理由は見ていない）。**残り**: 合わせた表と `join` の元がそういうピボットのとき、グリッドの並べ替え・絞り込みの行数（試していない）。**未確認**: MCP 経由、e2e は走らせていない（プレビューのモデルは、ピボットから作った表の行数が変わる）、速さ（静かな窓で。`Solid` は `PivotGroups` ごとに 1 度）。Excel は `tools/Check-Xlsx.ps1` でサンプル 17 冊が一致。
- （直す前の記録）r26 の残り: 1 か所の壊れたバイトで符号化が変わる（9）、ピボットの `rows` の名前を `where` で（6）、`min((T where …).列)`（10）、`zone local (+09:00)`（12）。

### 2026-12-14: 増分計算の正しさを、ランダムな編集で全計算と突き合わせた（DESIGN §11.172）

利用者のチェックリスト（`~\Downloads\soro-incremental-checklist.md`: 増分の結果が、開き直した全計算と一致すること）を受けて。

- **道具**: `RandomEditTests`（サンプル全部と数千行の合成の本に、ランダムな編集を 1 つずつ。各手で開き直した本と比べ、落ちたら最小の手順に縮める）、`EditsOfEachKindTests`（チェックリストの項目ごと）。ファイルの持ち方は 3 通り: エディタで開いている・ディスク（`BookCache` も）・輪郭読み。**増分の作りを触ったら、`$env:SORO_FUZZ='6'; $env:SORO_FUZZ_STEPS='24'` で `RandomEditTests` を回す**（15 分ほど。`SORO_FUZZ_LOG` に経過。ふだんは 1 回 × 12 手で、全テストに 20 秒ほど足すだけ）。直した後、396 回の実行（6 回 × 24 手、22 冊 × 3 通り）が全部一致した。
- **直した不具合 9 つ**（開き直せば正しく、打っている間だけ古い結果が残るもの）: 名前の解決（後からできた名前、打ちかけて直した式、同じ名前の列と値）、表の形（キー、列の一覧、見せる列）、ページの `{{ check 名前 }}` とチャートの引用、引用と `times`・`spans`、絞り込んだ表と `total`、行のない表の列、サーバーが抱える本と「無かったファイル」、別の表から作った表の列の型。
- **作り**: 事実の単位 `FactKey`（`Workbook.Units.cs`）。名前を引いて無かったこと・表の列の並び・キー・見せる列を、読んだ単位の 1 つとして記録する。記録は `TableData.Find` と `ByName<T>`（本の表・値の辞書）。**計算そのものが列を引くときは `Lookup`（記録しない）を使う。式や行の読み方が引くときは `Find`。**
- **チェックリストの漏れ**は DESIGN §11.172 に挙げた（名前、表の形、ページの check、サーバーが抱える本、版のつながり方、マーク、ファイルの現れ方、本と CSV の外の入力）。
- **速さは測った**（2026-12-14、静かな窓。DESIGN §11.172）: 直す前との差は、どの項目も揺れ（±5%）と区別がつかない。`Soro.Bench` の全項目も同じ。
- **番号を変えるとまだ出た**: 速さを測る途中で新しい番号を回したら 3 つ出て直した（`join` の相手の表が無い間の行、最初の `value` と誤りの文、表を見つけて読まない道）。最後の 792 回は全部一致したが、出尽くしたとは言えない。
- **未確認**: MCP 経由。`zone local`・環境変数など、本と CSV の外の入力。
- **行によらない条件つきの集計は 1 度だけ数える**（DESIGN §11.173。`col n = count(where price > 下限)` が 5,000 行で 14 秒だった）。その後のランダム編集で「行が 0 行の表」の抜けが 2 つ出て直した（`by` つきの問いの引用、キーの索引）。**単位を足すときは、表の行を読んだこと（`Note(t.Rows)`）を、行が 0 行でも記録する。**
- **「行 × 行」になっていた書き方を、測って見つけて直した**（DESIGN §11.174）: 列の式に書いた `after`・`before`・`within`・`during`、別の表から「列 = この行の値」「列 > この行の値」で尋ねる集計。4,000 行で 2〜9 秒だったものが 20〜50 ミリ秒。§11.175 で残りも: 条件の中の集計（4,000 行で 25 秒の打ち切り → 30 ms）、尋ねる側の値が 2 つ以上の列に掛かる条件、見つけた区間の `sum`・`avg`・`min`・`max`。測りの 81 通りはどれも行数に比例する。**測る道具は `ScalingProbeTests`**（`$env:SORO_PROBE_LOG` にファイル名を入れて、そのテストだけ走らせる。書き方ごとに、4,000 行と 16,000 行の時間と、その比。比が 16 に近いものが「行 × 行」）。文法を足したら、ここに 1 行足して回す。
- **さらに出て直したもの**（どれも番号を変えたランダム編集で）: 式の集計も累積和に乗せた後、表を作っている最中に「まだ作られていない表」を読んだ誤り（SR215）が、原因の `join` を消しても残った（そう読んだ単位は `Loose` にして、次の版で作り直す）。行が 0 行の表の、型を書いていない列が、計算の順で「未定」か text かに分かれた（行が無ければ、いつ尋ねても未定）。時刻の列が無い表で `after` を使う列が「式が深すぎる」と言った（時刻の列を探す途中で、その列自身を読んで入れ子になっていた）。閉じていない引用符で終わる CSV の後ろに足した行が、別の行として読まれた（`CsvTree`）。
- **気づき（直していない）**: 本を読むのは一度に 1 人が前提（3 スレッドで同時に読むと `RowStates` が壊れる）。


### 0.2.0 を出した（2026-12-14）

- タグ `v0.2.0`（利用者が打って push した）。v0.1.0（2026-12-12）から 140 コミットほど。
- `CHANGELOG.md` の `## 0.2.0` の節は、v0.1.0 以降のコミットの題と、この HANDOFF の「答えが変わる本」から起こした。一つ一つを実物で確かめ直してはいない。
- 出す前に通したもの（最後のコード `3487300` で）: `dotnet test -c Release`（CI と同じ）と Debug で 1,296 件、ランダム編集 6 回 × 24 手（396 回の実行）、e2e の 46 項目（本物のクリップボードで）、`tools/Check-Xlsx.ps1` でサンプル 17 冊（数式 14,563 個）が Excel 16 と一致。CI は 3 つの OS で緑（利用者が確かめた）。
- **出すときの手順は `docs/RELEASE.md`**。次の版も、`CHANGELOG.md` のいちばん上に節を書く → main を push → CI が緑 → タグ、の順。


## 3. 前からの覚え書き（2026-12-05 まで）

`tools/Test-Extension.ps1` を走らせている間は、ブラウザの確認など画面の焦点を奪うことを同時にしない（保存のコマンドが別の所へ行き、
1 項目が時間切れで落ちた。単独で走らせ直すと通る）。

公開までに埋める穴（2026-12-05 にユーザーへ示した順。5 つともできた。5 は DESIGN 10.8 の「大きなファイルと本」: 590 MB で 8.6 秒・2 GB が
1.2 秒・270 MB に。`view` と `chart` もできた（DESIGN 3.7）。残りは、そこに書いた制限と、スクリーンショット、マーケットプレイスへの公開）: 1 区切り文字の自動判定と .tsv、2 並べ替え、
3 行と列の挿入・削除と見出しの編集、4 置換、5 本（ピボット）を大きなファイルで使えるようにする（`CsvStore` から読む）

0. **グリッドを編集の主役にする**（DESIGN 10.8 の 2〜4。ユーザーの方針。1 はできた）。ユーザーが触って出た不具合を直すのが先。
   人の手でしか確かめられないもの: キーで打ち始めること、日本語入力、Ctrl+Z・Ctrl+S のキー（コマンドとしては通っている）

1. ユーザーが拡張を入れて触る（見た目と操作は、人が見るのがいちばん早い）。出た不具合を直す
2. ロックされていない画面で `tools/Test-Extension.ps1` を走らせ、本物のクリップボードで通ることを見る
3. `view` と `chart`。書き出しの残り（DESIGN 6.1: `cumsum`・`prev` の数式、グラフ）
4. グリッドに足すもの（DESIGN 10.8）: 行と列の挿入・削除、並べ替え、検索
5. 列をチャンクのまま持つ（100 万行の再計算の残りと、メモリ）。最初の計算を速くする
6. MCP サーバーを拡張から登録する。README を書く。git のリポジトリとライセンス（ユーザーが決める）

## AI 向けの資料（2026-12-07）

- `docs/GUIDE_FOR_LLM.md`: 本の書き方（文法）。MCP の `soro_readGuide` の部 `write`（既定）。
- `docs/TASKS_FOR_LLM.md`: 仕事ごとの手順（ログ分析、予算と実績、見積もりと what-if、データを直す、渡す）。部 `tasks`。
  載せた例は MCP で実際に通したもの。文法や道具を変えたら両方を合わせて直す。道具の説明（`Instructions`）には
  長い手順を入れない（会話のたびに毎回読み込まれる）。

