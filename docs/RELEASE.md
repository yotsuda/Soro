# リリースの手順

タグ `v<版>` を push すると、`.github/workflows/release.yml` が次をする。

1. テスト（Windows の `dotnet test`、拡張の型検査・単体テスト、実物の VS Code での e2e）。どれかが落ちたら何も出さない。
2. VS Code 拡張を 8 つのプラットフォーム（win32-x64/arm64、linux-x64/arm64/armhf、alpine-x64、
   darwin-x64/arm64）ごとに作る。言語サーバーと MCP サーバーを .NET ごと `server/` に入れる
   （self-contained、ReadyToRun、単一ファイルにはしない）。使う人は何も入れなくてよい。
3. CLI（`soro`）と MCP サーバー（`soro-mcp`）を 6 つのプラットフォームごとに zip / tar.gz にする。
   VS Code を使わない人（Claude Code だけ、ほかの MCP クライアント）向け。
4. どれも GitHub Release に添付する。リリースノートは `CHANGELOG.md` のいちばん上の節。
5. シークレット `VSCE_PAT` があれば、Marketplace に公開する（なければ添付だけ）。
6. 最後のジョブ `sums` が、この実行が作って添付したファイル（手で足したものは入らない。1 つのジョブが落ちたら、できた分）の `SHA256SUMS`、その各ファイルの来歴の証明（GitHub の
   artifact attestation。Sigstore で署名）、SBOM（`soro-v<版>.spdx.json`。NuGet は `packages.lock.json`、npm は
   `package-lock.json` が名指すもの）を作り、`SHA256SUMS` と SBOM を Release に足す（2026-12-21）。

NuGet の依存は `packages.lock.json` に固定してあり、CI と Release は locked mode で復元する（`Directory.Build.props`）。
パッケージを足す・版を変えたら `dotnet restore Soro.slnx --force-evaluate` で lock を作り直し、一緒にコミットする
（忘れると CI が NU1004 で落ちる）。

作りは Kakiwari のものと同じ（2026-12-06 に写した）。

## 初めてのリリースの前に（一度だけ）

- **CI を一度通す。** main を push すると `ci.yml` が Windows・Ubuntu・macOS でテストを走らせる。Soro は
  Windows でしか動かしたことがないので、ここで落ちた所を直してからタグを打つ。
- Marketplace のトークンをリポジトリのシークレット `VSCE_PAT` に入れる。
  Marketplace → Manage で、パブリッシャー `yotsuda` を持つ Microsoft アカウントの PAT を作る
  （Organization: All accessible organizations、Scopes: Marketplace の Manage）。Lily#・Kakiwari と同じパブリッシャー。
- スクリーンショットは `editors/vscode/media/screenshots/` にあり、`editors/vscode/README.md` が GitHub の raw URL
  （`raw.githubusercontent.com/yotsuda/Soro/main/…`）で参照する（2026-12-12）。パッケージには入れない（`.vscodeignore`）。
  README の画像は main に push されてから見える: タグより先に main を push する。撮り方は samples/tour の本と
  `C:\Data` に作った大きな CSV・JSON Lines（作るスクリプトはリポジトリに入れていない）。
- 名前の重なり（2026-12-06 に検索で調べた範囲）: Marketplace に "Soro" という拡張は見つからなかった。
  米国に SORO の登録商標が 1 件ある（登録 5680610、2019 年。指定商品は未確認）。大麻業界向けの CRM の
  会社 Soro Software（2019 年に買収された）も同名。表計算・CSV の製品は見つからなかった。

## 毎回

1. `CHANGELOG.md` のいちばん上に `## <版>` の節を書く（`[grid]` `[book]` などの印をつけた箇条）。
2. `editors/vscode/package.json` の `version` は、タグから自動で合わせるので直さなくてよい。
3. コミットして push し、タグを打って push する（`<版>` は `CHANGELOG.md` の節と同じ。違えば Release の
   最初のジョブが何も作らずに止まる）:

   ```
   git tag v<版>
   git push origin main v<版>
   ```

4. Actions の Release を見る。vsix の 8 つは 1 つずつ順に走る（初回に同時に走ると、Marketplace に
   拡張を作る競争で 1 つ以外が落ちる。Lily# 0.4.0 の教訓）。
5. Release に `SHA256SUMS` と `soro-v<版>.spdx.json` があること、来歴の証明が通ることを見る:
   `gh release download v<版> --repo yotsuda/soro --pattern 'soro-v*-win-x64.zip'` の後、
   `gh attestation verify soro-v<版>-win-x64.zip --repo yotsuda/soro`。

## 気をつけること

- **Marketplace は同じ版を二度受け付けない。** 途中で落ちたら、版を上げて出し直す。
- 失敗したプラットフォームがあっても、ほかは止めない（fail-fast: false）。落ちた理由をログで見る。
- macOS と Linux は手元に機械がないので、CI だけが確かめる。拡張は、CI と Release の両方が型検査・単体テスト
  （Ubuntu）と、実物の VS Code での e2e（`tools/Test-Extension.ps1`、Windows だけ）を回す。Release はこの 3 つ
  （`test`・`extension`・`e2e`）が通ってから作り始める: タグは CI を待たないので、同じ検査を Release にも置いた
  （`ci.yml` の `extension`・`e2e` を変えたら、`release.yml` の同じ名前のジョブも同じに直す）。macOS・Linux の
  画面は、どこでも動かしていない。
- 手元で入れて試すのは `tools/Package-And-Install.ps1`（このマシン向け、.NET が要る版）。