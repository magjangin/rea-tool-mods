using System.Text;
using PromptTests;

// 프롬프트 테스트 — 생성된 프롬프트의 내용과, 프롬프트에 적힌 명령이 실제 도구에서 동작하는지 검증합니다.
//   A. 생성 매트릭스: 8종 타겟 × 5가지 작업 폴더 상태(new/empty/resume/changed/differs)
//   B. 실행: 프롬프트의 명령을 그대로 픽스처에 실행 (ilspycmd, bsdtar, Il2CppDumper, Cpp2IL, asar, jadx)
//   C. ViewModel 흐름: 자동 판별 → 작업 폴더 → 경고 → 이어하기 → 기존 폴더 재사용
// 사용법: dotnet run --project tests/PromptTests [-- <fixtureRoot> <outDir>]   (또는 bat\run_prompt_tests.bat)
// 픽스처는 가짜 바이너리라 덤프 자체는 실패하는 것이 정상이며, 인자 순서 · 옵션 파싱 · 단계 간 경로 일치만 확인합니다.
// C 단계는 ReposRoot(H:\source\repos)에 ReaToolPromptTest* 임시 폴더를 만들었다가 지웁니다.
var fixtureBase = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "reatool-prompttest", "fixtures");
var outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "reatool-prompttest", "out");

var ctx = new TestContext(fixtureBase, outDir);
ctx.SetupFixtures();

PromptMatrixTests.Run(ctx);
ToolExecutionTests.Run(ctx);
await ViewModelAndResilienceTests.RunAsync(ctx);

// ───────── 결과 ─────────
var report = new StringBuilder();
report.AppendLine("| 영역 | 항목 | 결과 | 비고 |");
report.AppendLine("|---|---|---|---|");
foreach (var r in ctx.Results)
    report.AppendLine($"| {r.Area} | {r.Name} | {(r.Status == "PASS" ? "✅" : r.Status == "FAIL" ? "❌" : "⏭️")} {r.Status} | {r.Detail.Replace("|", "/").Replace("\n", " ")} |");
File.WriteAllText(Path.Combine(ctx.OutDir, "report.md"), report.ToString());

foreach (var r in ctx.Results.Where(r => r.Status != "PASS" || r.Area != "A.생성"))
    Console.WriteLine($"[{r.Status}] {r.Area} | {r.Name} | {(r.Detail.Length > 220 ? r.Detail[..220] + "…" : r.Detail)}");
Console.WriteLine($"\n상세 결과 · 샘플 프롬프트: {ctx.OutDir}");
Console.WriteLine($"TOTAL: {ctx.Results.Count(r => r.Status == "PASS")} pass, {ctx.Results.Count(r => r.Status == "FAIL")} fail, {ctx.Results.Count(r => r.Status == "SKIP")} skip");
return ctx.Results.Any(r => r.Status == "FAIL") ? 1 : 0;
