# Repository Guidelines

REA is a local-only reverse-engineering CLI/MCP tool paired with `ReaToolMods` (.NET 10 / Avalonia).
Toolchain: [.nvmrc](.nvmrc), `package.json#packageManager` (Cursor Cloud installs Node under `/usr/local/bin`).

## Always-On Invariants

1. **Authority & Safety**: Ghidra uses ephemeral DBs with no binary/GUI mutation (Win Ghidra P0 read-only); IDA is read-only (never save/close GUI DB). Config edits are additive, idempotent, backed up; `rea setup` requires approval before writing/Hopper install; no unrelated installs. Redact transport auth & explicitly marked secrets only.
2. **Large Target Slicing (>10MB PE / IL2CPP)**: Never call `open_binary` on large PEs or `GameAssembly.dll` / `libil2cpp.so` / `UnityFramework`. Slice via `tools/pe_slice.py` (`node tools/pe-slice.mjs`) or inspect mobile/Mach-O via `tools/il2cpp_asm.py` (`node tools/il2cpp-asm.mjs`), then open the <1MB slice PE.
3. **Architecture & Ownership**: Dependencies flow inward (domain -> provider -> application -> CLI/MCP). Keep one owner per interpretation/resource (`src/process/`), model failures with `Result`, validate JSON Schemas against dialect/contracts.
4. **Evidence & Performance**: Distinguish observations, derivations, inferences, unknowns; preserve Evidence provenance. Optimize: (1) tokens/context, (2) analysis time, (3) CPU/memory.
5. **Repo & PR Hygiene**: Never commit binaries, credentials, `dist/`, `node_modules/`, or ignored outputs (`docs/public/product-catalog.json`, `docs/verification/managed-conformance-*.json`, `skills/`). Leave PR **Author readiness** unchecked and PRs in draft until human review.

## Key Commands

- `dotnet build -c Release` / `dotnet test -c Release` — `ReaToolMods` (.NET 10 / Avalonia 12.2.2) 솔루션 Release 빌드
- `dotnet run --project tests/PromptTests -c Release` (또는 `bat\run_prompt_tests.bat`) — 8종 타겟 · 로컬 아카이빙·오프라인 폴백 모드 · DRM/인증 우회 차단 가드 · 도구 실행 · ViewModel · 내성/병목 회귀 테스트
- `npm ci` / `npm run build:cached` — install locked deps / build runtime & skill
- `npm run test:local -- PATH...` / `npm run test:focused -- PATH...` — source / focused tests
- `npm run check:fast` / `npm run docs:check` (`npm run check:pr` optional) — lint, typecheck, docs check

## Documentation Routing

| 작업 영역 | 문서 | 포함 내용 |
|---|---|---|
| 권한·아키텍처·성능 | [product-authority-and-architecture.md](docs/handover/product-authority-and-architecture.md) | fail-closed, Ghidra/IDA, 레이어/소유권/`Result`, 성능 |
| 대형 바이너리 슬라이싱 | [large-target-slicing-and-tools.md](docs/handover/large-target-slicing-and-tools.md) | >10MB PE·IL2CPP, `pe_slice`/`il2cpp_asm` 워크플로 |
| 개발·테스트·이슈·PR | [development-testing-and-pr.md](docs/handover/development-testing-and-pr.md) | 툴체인, 생성 산출물, 테스트, Commit, 이슈/PR |
| 코드 스니펫·녹스·프롬프트 | [CODE_SNIPPETS.md](docs/CODE_SNIPPETS.md) · [NOX_WORKFLOW.md](docs/NOX_WORKFLOW.md) · [PROMPT_TEST.md](docs/PROMPT_TEST.md) | 스니펫, 녹스 APK/Frida, `PromptTests` |
| 사용 범위·모딩 배경 | [USAGE_SCOPE.md](docs/USAGE_SCOPE.md) · [WHY_GAME_MODDING.md](docs/WHY_GAME_MODDING.md) | 허용/금지 범위, 게임 모딩 관행 |
| 설계·테스트·기여 원본 | [README.md](README.md#choosing-a-deep-analysis-provider) · [CONTRIBUTING.md](CONTRIBUTING.md) | [architecture.mermaid](docs/architecture.mermaid), [tool-design.md](docs/tool-design.md), [testing.md](docs/testing.md) |

<!-- BEGIN:turborepo-agent-rules -->

# This is NOT the Turborepo you know

Turborepo configuration, task behavior, and CLI commands can vary between installed versions and may differ from your training data. Resolve the `turbo` package from this file's directory or relevant workspace; in monorepos, it may not be visible from the repository root. For example, run `node -p "require.resolve('turbo/package.json')"` from a workspace that depends on `turbo`.

Read `docs/README.md` inside that installed package first, then read the relevant pages from its `docs/` directory before changing Turborepo configuration or commands. Heed deprecation notices. These bundled docs match the installed package version and are available without network access.

This block is written and re-added by `turbo` before repository-scoped commands when an AI agent is detected. In the Turborepo source repository, its template is defined in `crates/turborepo-cli/src/cli/agent_guidance.rs`. Removing the managed block while updates are enabled means a later qualifying invocation will add it again. Set `"agentGuidance": false` in the root `turbo.json` or `turbo.jsonc` to opt out; this does not remove an existing block. Keep the block committed with your work to avoid an uncommitted change on the next agent invocation.
<!-- END:turborepo-agent-rules -->

## 화면 모양 (2026-12-23)

- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.
