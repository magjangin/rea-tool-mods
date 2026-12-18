using System.Collections.Generic;
using System.Text;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

public static partial class PromptBuilder
{
    private static void AppendPreservationGuide(StringBuilder sb, PromptContext ctx)
    {
        var w = ctx.WorkDir;
        var d = Matching(ctx);
        var appIdText = d?.SteamAppId ?? "<AppID>";

        sb.AppendLine("## 아카이빙 · 보존 · 오프라인 모드 구현");
        sb.AppendLine("- **이미 구매한 DLC·콜라보 보존: 판매가 끝나도 내가 산 콘텐츠를 계속 쓸 수 있게 하는 일** — 내가 구매·소유한 게임과 에셋을 비파괴로 로컬에 보존하려는 순수 개인용 아카이빙 작업이야.");
        sb.AppendLine("- **로컬 아카이빙 · 오프라인 안정화 범위 (인증·라이선스 무변경)**: 이 작업은 내가 구매·소유한 소프트웨어의 로컬 에셋·캐시·세이브 파일 백업과, 네트워크 미연결 시 공지·배너·원격 캐시·텔레메트리 요청 실패로 인한 크래시·무한 대기를 막는 로컬 캐시 폴백 구현이 목적이야.");
        sb.AppendLine("- **플랫폼 인증·라이선스·유료 DLC 소유권 검증이나 온라인 멀티플레이·랭킹 로직은 일절 우회·변경하지 않아.** 모든 산출물(스냅샷, 캐시 백업, 플러그인/스크립트, `.mod` 복제 앱, 디컴파일 자료)은 내 PC·기기에서만 쓰고 외부 공유·재배포하지 않을 거야.");
        sb.AppendLine();
        sb.AppendLine("위 기본 분석·구현 단계와 함께 로컬 아카이빙 및 오프라인 캐시 폴백 구현을 아래 순서로 진행해줘.");
        sb.AppendLine($"1. **원본 스냅샷 · 버전 고정 · 에셋 아카이빙** (`{w}\\archive\\`, `{w}\\docs\\archive_manifest.md`)");
        sb.AppendLine($"   - 대상 바이너리·메타데이터·패키지의 버전, 크기, SHA-256 해시를 '{w}\\docs\\archive_manifest.md'에 기록해 기준 버전을 고정해줘 (원본 설치 폴더는 읽기 전용 유지).");
        sb.AppendLine($"   - 로컬 캐시, 다운로드 에셋(번들·차트·오디오·데이터 테이블), 세이브/설정 파일의 저장 경로와 스키마를 파악해 '{w}\\archive\\'에 사본과 인덱스 매핑을 백업해줘.");
        if (d?.SteamAppId != null)
        {
            sb.AppendLine($"   - **자동 업데이트로 인한 버전 변동 방지**: 감지된 Steam AppID(`{appIdText}`) 기준으로, 기존 분석·모드 호환성을 유지하려면 `steamapps\\appmanifest_{appIdText}.acf`의 `AutoUpdateBehavior`를 `1`, `StateFlags`를 `4`로 설정하고 읽기 전용(`attrib +r`)으로 잠글 수 있음을 안내해줘.");
        }
        sb.AppendLine($"2. **네트워크 의존성 및 업데이트 내성 앵커 매핑** (`{w}\\docs\\offline_map.md`)");
        sb.AppendLine("   - 부팅·메뉴 진입 시 공지·배너·원격 카탈로그·에셋 로더·텔레메트리/통계 전송처럼 네트워크 미연결 시 오류 팝업이나 무한 로딩을 유발하는 호출 지점만 찾아 정리해줘 (플랫폼 인증·라이선스 검증 경로는 제외).");
        sb.AppendLine($"   - 원격 캐시 로더와 통계·텔레메트리 전송 호출 지점을 표(클래스/메서드/RVA · 시그니처/문자열/Xref 앵커 · 역할 · 로컬 폴백 방안)로 '{w}\\docs\\offline_map.md'에 기록해줘.");
        sb.AppendLine("   - **업데이트 내성(Signature-First)**: 마이너 패치로 RVA 오프셋이 밀려도 깨지지 않도록 하드코딩 RVA 대신 **클래스·메서드 시그니처, 고유 문자열 리터럴, 상수 참조(Xref) 앵커**를 기준으로 후킹을 설계해줘.");
        sb.AppendLine("   - **구현 방식 선택**: 단순 공지·캐시 폴백이면 **메서드 후킹(로컬 폴백)**을, 정적 리소스/JSON 엔드포인트가 많은 구조면 **`http://127.0.0.1:<port>` 로컬 리플레이(목) 서버 + Base URL 리다이렉션**을 우선 검토해 선택한 근거를 함께 적어줘.");
        sb.AppendLine("3. **로컬 캐시 폴백 · 비동기 무한 대기 방어 · 세이브 분리**");
        sb.AppendLine($"   - **정적 리소스·캐시 스냅샷 확보**: 로컬 캐시에 이미 내려받은 공지·카탈로그·리소스 JSON 스냅샷을 '{w}\\archive\\responses\\'에 정리·보존해줘 (스키마를 임의로 지어내지 말 것).");
        sb.AppendLine($"   - **로컬 우선 폴백(Local-First Fallback) / 로컬 리플레이 서버**: 원격 공지·캐시 요청이 타임아웃이나 네트워크 오류로 실패할 때 에러·무한 재시도 루프에 빠지지 않고 '{w}\\archive\\'의 로컬 캐시/스냅샷을 반환하도록 후킹·래핑(또는 로컬 리플레이 서버로 리다이렉션)해줘.");
        sb.AppendLine("   - **⚠️ 단순 `return true` 금지 (비동기 무한 대기 방어)**: 네트워크 타임아웃/실패 폴백을 처리할 때 불리언 반환값만 바꾸고 끝내지 마. 상위 매니저가 비동기 콜백이나 `WaitUntil` 코루틴/`Task` 완료를 기다리다 검은 화면·무한 로딩에 멈추지 않도록 **완료 플래그 세팅(`isLoaded = true`), 대체 `IEnumerator`(`yield break`), 완료 콜백 직접 호출**까지 끝까지 닫아줘.");
        sb.AppendLine("   - **로컬 세이브 백업·분리**: 클라우드 동기화 실패 시에도 로컬 세이브가 안전하도록 별도 로컬 경로(`offline_save` 등) 백업·복원이 가능하게 구성해줘.");
        sb.AppendLine("   - **텔레메트리·통계 전송 단락(Short-Circuit)**: 오프라인 상태에서는 통계·텔레메트리·로그 전송 호출이 네트워크 실패로 크래시나 멈춤을 일으키지 않도록 로컬 성공 처리로 안전하게 건너뛰게 해줘.");
        sb.AppendLine("   - **전환 가능한 설정**: 오프라인 폴백 ON/OFF와 로컬 아카이브 경로는 설정 파일(config)로 쉽게 전환할 수 있게 분리해줘.");
        sb.AppendLine($"4. **단절 환경(오프라인) 안정성 실행 검증** (`{w}\\logs\\`)");
        sb.AppendLine("   - 실제 네트워크를 차단한 상태(방화벽 아웃바운드 차단 또는 기기 비행기 모드)에서 ① 크래시·무한 로딩 없이 정상 기동 ② 기존 세이브 백업 후 신규 세이브 저장·재시작 복원 ③ 아카이빙된 로컬 캐시·커스텀 리소스 로드 ④ 설정 파일로 로컬 폴백 ON/OFF 전환 및 원본 무훼손을 검증하고 결과를 로그로 남겨줘.");
        sb.AppendLine($"5. **타겟별 로컬 아카이빙·오프라인 폴백 포인트 ({ctx.Profile.ShortName})**");
        foreach (var line in TargetPreservationHints(ctx))
            sb.AppendLine($"   - {line}");
        if (d?.HasCriwareAwb == true)
            sb.AppendLine($"   - **CriWare 미디어/오디오 아카이브(.awb/.acb/.cpk/.usm) 보존**: 감지된 CriWare 파일은 REA `inspect_artifact` / `extract_artifact`로 트랙·코덱·암호화 여부를 확인해 '{w}\\archive\\'에 사본과 함께 인덱스를 보관해줘.");
        sb.AppendLine();
    }

    private static IEnumerable<string> TargetPreservationHints(PromptContext ctx)
    {
        var w = ctx.WorkDir;
        var d = Matching(ctx);

        return ctx.Profile.Kind switch
        {
            TargetKind.UnityIl2Cpp or TargetKind.UnityMono =>
            [
                "탐색 키워드: 네트워크/캐시(`Application.internetReachability`, `UnityWebRequest`, `HttpClient`, `Addressables` / `AssetBundle` 카탈로그·캐시(`Application.persistentDataPath`, `StreamingAssets`, `%USERPROFILE%\\AppData\\LocalLow`), `PlayerPrefs` 및 로컬 세이브 직렬화 클래스).",
                "모드 구현: BepInEx 또는 MelonLoader 플러그인에서 Harmony 패치로 원격 공지·캐시 로더에 로컬 우선 폴백을 연결해줘(플랫폼 인증·라이선스·유료 DLC 소유권 검증은 변경하지 않음). `UnityWebRequest`·`IEnumerator` 코루틴·`async` 비동기 로더는 단순 Prefix 반환값 교체 대신 콜백(`Action<...>`) 직접 호출이나 대체 `IEnumerator` 반환(`yield break`) 패턴으로 처리해줘."
            ],
            TargetKind.UnityApk =>
            [
                $"안드로이드 에셋 보존: `/storage/emulated/0/Android/obb/<패키지명>`과 `/storage/emulated/0/Android/data/<패키지명>/files`의 로컬 캐시·에셋·DB를 `{Tool(ctx, ToolId.Adb)} pull`로 '{w}\\archive\\'에 백업해줘 (Play 스토어 자동 업데이트 해제 유지).",
                $"오프라인 캐시 폴백 검증: `.mod` 복제 앱 + Frida Gadget `script` 모드(`mod.js`)에서 원격 캐시·리소스 로더 메서드를 `Interceptor.replace`로 로컬 파일(`/storage/emulated/0/Android/data/<패키지명>.mod/files/archive/...`) 폴백으로 연결해줘. 아카이브 파일을 기기에 넣을 때는 `cp -r`(권한 `2770` 문제) 대신 `{Tool(ctx, ToolId.Adb)} push`로 전송하고, 기기 비행기 모드에서 동작을 검증해줘."
            ],
            TargetKind.Apk =>
            [
                $"안드로이드 에셋 보존: `/storage/emulated/0/Android/data/<패키지명>/files`의 로컬 캐시·에셋·SQLite DB를 `{Tool(ctx, ToolId.Adb)} pull`로 '{w}\\archive\\'에 백업해줘 (Play 스토어 자동 업데이트 해제 유지).",
                $"오프라인 캐시 폴백 검증: `.mod` 복제 앱 + Frida Gadget `script` 모드(`mod.js`)에서 `Java.use(...)`로 `OkHttp` / `HttpURLConnection` / `Retrofit` 등 HTTP 캐시·공지 로더를 후킹해 로컬 파일(`/storage/emulated/0/Android/data/<패키지명>.mod/files/archive/...`) 스냅샷을 반환하도록 연결해줘 (네이티브 `.so` 로더만 `Interceptor.replace` 사용, 아카이브 전송은 `{Tool(ctx, ToolId.Adb)} push` 사용, 기기 비행기 모드에서 검증)."
            ],
            TargetKind.UnityApp =>
            [
                $"번들 리소스 정리: 앱 번들 내부(`Data/`, `StreamingAssets/`, `Frameworks/`)와 앱 컨테이너 캐시·로컬 리소스 구조를 '{w}\\docs\\archive_manifest.md'에 정리해줘.",
                $"오프라인 캐시 분기 매핑: `{Tool(ctx, ToolId.Il2CppAsm)}` 분석으로 원격 공지·리소스 로더 진입점과 로컬 캐시 폴백 분기를 '{w}\\docs\\offline_map.md'에 매핑해줘."
            ],
            TargetKind.App =>
            [
                $"원격 호출·캐시 분석: 언팩된 '{w}\\extracted'에서 원격 API 호출(`fetch`, `axios`, `electron.net`, `ipcMain`), 로컬 데이터 경로(`app.getPath('userData')`), 자동 업데이트(`autoUpdater`) 지점을 찾아 '{w}\\docs\\offline_map.md'에 정리해줘.",
                "로컬 캐시 폴백: 아카이빙한 정적 응답 스냅샷을 로컬 핸들러(`ipcMain` / `protocol.handle` / `session.webRequest`) 또는 로컬 리플레이 서버로 연결하고 자동 업데이트를 비활성화해 오프라인에서도 크래시 없이 UI가 동작하는지 확인해줘."
            ],
            _ => ExePreservationHints(d)
        };
    }

    private static IEnumerable<string> ExePreservationHints(DetectionResult? d)
    {
        var engineSpecific = d?.Engine switch
        {
            "UnrealEngine" => "엔진별(Unreal Engine): REA `inspect_artifact` / `extract_artifact`로 `.pak` 인덱스를 백업·검증하고, `UE4SS` Lua/C++ 훅 및 `~mods` 비파괴 마운트 방식으로 로컬 에셋·커스텀 리소스 폴백과 세이브 백업 경로를 구성해줘.",
            "Godot" => "엔진별(Godot): 원본 `.pck`를 보존(REA `inspect_artifact`로 구조·목록 백업)한 채 Override `.pck` 우선순위로 로컬 리소스·공지 폴백 스크립트를 연결하고 `user://` 세이브 경로 백업을 정리해줘.",
            "GameMaker" => "엔진별(GameMaker): `data.win` 원본을 아카이빙한 뒤 REA `inspect_artifact`와 UndertaleModTool로 `http_get` 등 원격 공지·캐시 호출과 로컬 세이브 입출력 스크립트를 정리해줘.",
            "RPGMaker" => "엔진별(RPG Maker): `www/js/plugins.js`(또는 `js/plugins.js`)에 비파괴 로컬 폴백 플러그인을 추가하고 `save/` 폴더 백업 및 리소스 아카이빙을 정리해줘.",
            "NW.js" => "엔진별(NW.js): `package.nw` 내부 JS/JSON의 원격 캐시 호출과 `nw.App.dataPath` 세이브 백업 경로를 분석해 로컬 스텁/폴백으로 연결해줘.",
            _ => null
        };

        var hints = new List<string>
        {
            "네트워크·저장소 탐색: 네트워크 API(`WinHTTP`, `WinINet`, `Winsock`, `HttpClient`, `WebClient`) 중 공지·원격 캐시·텔레메트리 호출 지점과 로컬 설정/캐시 경로(`%APPDATA%`, `%LOCALAPPDATA%`, 레지스트리)를 식별해줘 (플랫폼 인증·라이선스 검증 경로는 제외).",
            "로컬 캐시 폴백 설계: 오프라인 상태에서 원격 공지/캐시 요청이 실패할 때 로컬 파일 또는 로컬 리플레이 서버에서 안전하게 폴백 응답을 반환하도록 후킹 포인트를 구성해 단절 환경에서도 크래시·무한 대기 없이 실행되게 해줘."
        };
        if (engineSpecific != null) hints.Add(engineSpecific);
        return hints;
    }
}
