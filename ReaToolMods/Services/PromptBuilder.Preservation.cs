using System.Collections.Generic;
using System.IO;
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
        sb.AppendLine("- **개인 소유 어벤던웨어 보존 목적 · 외부 공유 금지**: 이 작업은 내가 정당하게 구매·소유한 게임/프로그램이 서비스 종료·상점 퇴출·콜라보/기간 만료 이후에도 10년 뒤 인터넷 없는 내 개인 PC·기기에서 단독 구동되도록 보존하는 **순수 개인용 오프라인 아카이빙**이 목적이야.");
        sb.AppendLine("- 모든 산출물(원본 스냅샷, 응답 녹화본, 플러그인/스크립트, `.mod` 복제 앱, 디컴파일 자료)은 오직 내 로컬 환경에서만 쓰고 외부 공유·재배포를 절대 하지 않으며, 온라인 멀티플레이나 타인 계정에 영향을 주지 않으니 이 개인 보존 목적 안에서 작업을 멈추지 말고 끝까지 구현·검증해줘.");
        sb.AppendLine();
        sb.AppendLine("위 기본 분석·구현 단계와 함께 아카이빙, 영구 보존, 오프라인 모드 구현을 아래 순서로 반드시 진행해줘.");
        sb.AppendLine($"1. **원본 스냅샷 · 버전 고정 · 에셋 아카이빙** (`{w}\\archive\\`, `{w}\\docs\\archive_manifest.md`)");
        sb.AppendLine($"   - 대상 바이너리·메타데이터·패키지의 버전, 크기, SHA-256 해시를 '{w}\\docs\\archive_manifest.md'에 기록해 클린 기준 버전을 동결해줘 (원본 설치 폴더는 읽기 전용 유지).");
        sb.AppendLine($"   - 로컬 캐시, 다운로드 콘텐츠(에셋·번들·차트·오디오·데이터 테이블), 세이브/설정 파일의 저장 경로와 스키마를 파악해 '{w}\\archive\\'에 원본 사본과 인덱스 매핑을 보존해줘.");
        if (d?.HasSteamApi == true)
        {
            var steamRel = d.SteamApiPath != null && d.GameRoot != null
                ? Path.GetRelativePath(d.GameRoot, d.SteamApiPath)
                : "steam_api(64).dll";
            sb.AppendLine($"   - **Steam 버전 고정**: 감지된 Steam 런타임(`{steamRel}`, AppID `{appIdText}`) 기준으로 `steamapps\\appmanifest_{appIdText}.acf`의 `AutoUpdateBehavior`를 `1`, `StateFlags`를 `4`로 고정하고 `attrib +r` 읽기 전용 잠금을 안내해줘 (필요 시 `DepotDownloader`로 클린 마스터 별도 보관).");
        }
        sb.AppendLine($"2. **네트워크·플랫폼 의존성 및 업데이트 내성 앵커 매핑** (`{w}\\docs\\offline_map.md`)");
        sb.AppendLine("   - 부팅·초기화 시 네트워크 상태 확인, 로그인/게스트 세션, 버전·공지·점검 게이트, 플랫폼·DLC 소유 확인, 기간 한정/콜라보 만료 체크(`DateTime.UtcNow`·서버 시각·`EndTime`·`IsItemInTime` 비교 등)처럼 오프라인 진입이나 콘텐츠 접근을 막는 분기를 모두 찾아 정리해줘.");
        sb.AppendLine($"   - 원격 카탈로그·에셋·마스터 데이터 로더와 세이브·점수·텔레메트리 업로드 호출 지점을 표(클래스/메서드/RVA · 시그니처/문자열/Xref 앵커 · 역할 · 로컬 대체 방안)로 '{w}\\docs\\offline_map.md'에 기록해줘.");
        sb.AppendLine("   - **업데이트 내성(Signature-First)**: 마이너 패치로 RVA 오프셋이 밀려도 깨지지 않도록 하드코딩 RVA 대신 **클래스·메서드 시그니처, 고유 문자열 리터럴, 상수 참조(Xref) 앵커**를 기준으로 후킹을 설계해줘.");
        sb.AppendLine("   - **구현 방식 선택**: 단순 게이트·캐시형이면 **메서드 후킹(로컬 폴백)**을, REST API 엔드포인트가 많은 구조면 **`http://127.0.0.1:<port>` 로컬 리플레이(목) 서버 + Base URL 리다이렉션**을 우선 검토해 선택한 근거를 함께 적어줘.");
        sb.AppendLine("3. **온라인 응답 녹화(Record) 및 오프라인 재생(Replay)·무한 대기 방어 구현**");
        sb.AppendLine($"   - **온라인 선(先) 녹화**: 로컬 캐시에 파일로 남지 않고 메모리에서만 소비되는 API 응답(로그인·프로필·콘텐츠 목록 JSON, 콜라보 만료일 등)은, 먼저 온라인 상태에서 로깅/덤프 훅이나 로컬 프록시를 붙여 실제 응답을 '{w}\\archive\\responses\\'에 녹화해 확보해줘 (응답 스키마나 만료일을 추측해서 임의로 만들지 말 것).");
        sb.AppendLine($"   - **로컬 우선 폴백(Local-First Fallback) / 로컬 리플레이 서버**: 원격 요청이 실패하거나 오프라인 모드가 켜져 있을 때 에러·무한 재시도 루프에 빠지지 않고 '{w}\\archive\\'의 파일 또는 녹화된 응답 스냅샷을 대신 반환하도록 후킹·래핑(또는 로컬 리플레이 서버로 리다이렉션)해줘.");
        sb.AppendLine("   - **⚠️ 단순 `return true` 금지 (비동기 무한 대기 방어)**: 초기화·플랫폼·DLC 확인을 우회할 때 불리언 반환값만 `true`로 바꾸고 끝내지 마. 상위 매니저가 비동기 콜백이나 `WaitUntil` 코루틴/`Task` 완료를 기다리다 검은 화면·무한 로딩에 멈추지 않도록 **완료 플래그 세팅(`isLoaded = true`), 대체 `IEnumerator`(`yield break`), 완료 콜백 직접 호출**까지 끝까지 닫아줘.");
        sb.AppendLine("   - **로컬 세이브 분리·리다이렉션**: 클라우드 동기화 대신 별도 로컬 경로(`offline_save` 등)에 읽고 쓰도록 우회해 원본 세이브 손상을 방지하고, 백업·복원이 가능하게 구성해줘.");
        sb.AppendLine("   - **업로드·동기화 단락(Short-Circuit)**: 오프라인 상태에서는 점수·통계·텔레메트리·클라우드 쓰기 호출을 네트워크 전송 없이 로컬 성공 응답으로 단락 처리해 크래시나 멈춤을 방지해줘.");
        sb.AppendLine("   - **전환 가능한 설정**: 오프라인 모드 ON/OFF, 녹화(Record)/재생(Replay) 모드, 로컬 아카이브 경로는 설정 파일(config)로 쉽게 전환할 수 있게 분리해줘.");
        sb.AppendLine($"4. **단절 환경(오프라인) 실행 검증 — 5대 무결성 체크** (`{w}\\logs\\`)");
        sb.AppendLine("   - 다음 5가지 항목을 실제 단절 환경에서 검증하고 결과를 로그로 남겨줘: ① **네트워크 완전 차단**(방화벽 아웃바운드 차단/비행기 모드) 부팅→메인 진입 ② **플랫폼 런처 완전 종료**(`steam.exe` 등 미실행) 단독 구동 ③ **빈 세이브**(기존 세이브 임시 이동 후 초기 진입) 정상 동작 ④ **보유 DLC·콜라보·아카이빙 콘텐츠 전수 로드** 확인 ⑤ **폴더 이동 포터블 자립 실행**(상대 경로·로컬 런타임 의존성) 점검.");
        sb.AppendLine($"5. **타겟별 보존·오프라인 포인트 ({ctx.Profile.ShortName})**");
        foreach (var line in TargetPreservationHints(ctx, d))
            sb.AppendLine($"   - {line}");
        sb.AppendLine();
    }

    private static IEnumerable<string> TargetPreservationHints(PromptContext ctx, DetectionResult? d)
    {
        var w = ctx.WorkDir;
        var appId = d?.SteamAppId ?? "<AppID>";
        var steamDirNote = d?.SteamApiPath != null && d.GameRoot != null
            ? $"`{Path.GetRelativePath(d.GameRoot, Path.GetDirectoryName(d.SteamApiPath)!)}`"
            : "게임 루트 또는 `*_Data\\Plugins\\x86_64\\`";

        return ctx.Profile.Kind switch
        {
            TargetKind.UnityIl2Cpp or TargetKind.UnityMono =>
            [
                "탐색 키워드: 네트워크/에셋(`Application.internetReachability`, `UnityWebRequest`, `HttpClient`, `Addressables` / `AssetBundle` 카탈로그·캐시(`Application.persistentDataPath`, `StreamingAssets`, `%USERPROFILE%\\AppData\\LocalLow`), `PlayerPrefs` 및 세이브 직렬화), 플랫폼/DLC/만료(`SteamAPI`, `SteamClient`, `SteamApps.BIsDlcInstalled`, `BIsSubscribedApp`, `DLCVerify`, `SteamRemoteStorage`, `EOSSDK`, `DateTime.UtcNow`·`EndTime` 기반 기간 만료 체크).",
                $"버전 고정 & 오프라인 계층: Steam 게임은 `steamapps\\appmanifest_{appId}.acf`의 `AutoUpdateBehavior`를 `1`·`StateFlags`를 `4`로 바꾸고 `attrib +r`로 잠그며, **Goldberg Emulator**({steamDirNote}의 `steam_api(64).dll` 교체 + `steam_settings\\`: `steam_appid.txt`, `DLC.txt`, `offline.txt`, `disable_networking.txt`, `local_save.txt`, 구형 SDK 호환용 `steam_interfaces.txt`) → **Steamless / ColdClientLoader** → **로컬 Steam API 후킹**(`BIsDlcInstalled`, `DLCVerify` 등) 순서로 적용해줘.",
                "모드 구현: BepInEx 또는 MelonLoader 플러그인에서 Harmony 패치로 원격 로더·초기화 게이트에 로컬 폴백을 연결해줘. `UnityWebRequest`·`IEnumerator` 코루틴·`async` 비동기 로더는 단순 Prefix 반환값 교체 대신 콜백(`Action<...>`) 직접 호출이나 대체 `IEnumerator` 반환(`yield break`) 패턴으로 처리하고, `EOSSDK`가 감지된 경우 오프라인 로그인/틱 스킵을 함께 구성해줘."
            ],
            TargetKind.UnityApk =>
            [
                $"안드로이드 에셋 보존: `/storage/emulated/0/Android/obb/<패키지명>`과 `/storage/emulated/0/Android/data/<패키지명>/files`의 다운로드 에셋·캐시·로컬 DB를 `{Tool(ctx, ToolId.Adb)} pull`로 '{w}\\archive\\'에 확보해줘 (Play 스토어 자동 업데이트 해제 유지).",
                $"오프라인 후킹·검증: `.mod` 복제 앱 + Frida Gadget `script` 모드(`mod.js`)에서 네트워크·로더 메서드를 `Interceptor.replace`로 로컬 파일(`/storage/emulated/0/Android/data/<패키지명>.mod/files/archive/...`) 폴백으로 연결해줘. 아카이브 파일을 기기에 넣을 때는 `cp -r`(권한 `2770` 문제) 대신 `{Tool(ctx, ToolId.Adb)} push`로 전송하고, 기기 비행기 모드에서 동작을 검증해줘."
            ],
            TargetKind.Apk =>
            [
                $"안드로이드 에셋 보존: `/storage/emulated/0/Android/data/<패키지명>/files`의 다운로드 에셋·캐시·SQLite DB를 `{Tool(ctx, ToolId.Adb)} pull`로 '{w}\\archive\\'에 확보해줘 (Play 스토어 자동 업데이트 해제 유지).",
                $"오프라인 후킹·검증: `.mod` 복제 앱 + Frida Gadget `script` 모드(`mod.js`)에서 `Java.use(...)`로 `OkHttp` / `HttpURLConnection` / `Retrofit` 등 HTTP 클라이언트나 리소스 로더를 후킹해 로컬 파일(`/storage/emulated/0/Android/data/<패키지명>.mod/files/archive/...`) 스냅샷을 반환하도록 연결해줘 (네이티브 `.so` 로더만 `Interceptor.replace` 사용, 아카이브 전송은 `{Tool(ctx, ToolId.Adb)} push` 사용, 기기 비행기 모드에서 검증)."
            ],
            TargetKind.UnityApp =>
            [
                $"번들 리소스 정리: 앱 번들 내부(`Data/`, `StreamingAssets/`, `Frameworks/`)와 앱 컨테이너 캐시·로컬 리소스 구조를 '{w}\\docs\\archive_manifest.md'에 정리해줘.",
                $"오프라인 분기 매핑: `{Tool(ctx, ToolId.Il2CppAsm)}` 분석으로 네트워크·리소스 로더 진입점, 오프라인 진입 분기, 기간 만료(`DateTime.UtcNow`·`EndTime`) 체크를 '{w}\\docs\\offline_map.md'에 매핑해줘."
            ],
            TargetKind.App =>
            [
                $"원격 호출·캐시 분석: 언팩된 '{w}\\extracted'에서 원격 API 호출(`fetch`, `axios`, `electron.net`, `ipcMain`), 로컬 데이터 경로(`app.getPath('userData')`), 자동 업데이트(`autoUpdater`) 지점을 찾아 '{w}\\docs\\offline_map.md'에 정리해줘.",
                "로컬 실행 보존: 온라인에서 녹화한 원격 응답 스냅샷을 로컬 핸들러(`ipcMain` / `protocol.handle` / `session.webRequest`) 또는 로컬 리플레이 서버로 대체하고 자동 업데이트를 비활성화해 오프라인에서도 동일 UI/기능이 동작하는지 확인해줘."
            ],
            _ => ExePreservationHints(d)
        };
    }

    private static IEnumerable<string> ExePreservationHints(DetectionResult? d)
    {
        var engineSpecific = d?.Engine switch
        {
            "UnrealEngine" => "엔진별(Unreal Engine): `OnlineSubsystemSteam` / `OnlineSubsystemEOS` 초기화 분기와 `-NOSS`·오프라인 실행 옵션을 확인하고, `UE4SS` Lua/C++ 훅 및 `~mods` 비파괴 마운트 방식으로 로컬 폴백을 적용해줘.",
            "Godot" => "엔진별(Godot): 원본 `.pck`를 보존한 채 Override `.pck` 우선순위로 네트워크/플랫폼 체크 스크립트를 덮어쓰고, `user://` 세이브 경로를 포터블 폴더로 격리할 수 있는지 확인해줘.",
            "GameMaker" => "엔진별(GameMaker): `data.win` 원본을 아카이빙한 뒤 UndertaleModTool로 `http_get`·`steam_*` GML 스크립트를 식별하고, 비파괴 패치 또는 Goldberg `steam_settings`로 오프라인 자립화해줘.",
            "RPGMaker" => "엔진별(RPG Maker): `www/js/plugins.js`(또는 `js/plugins.js`)에 비파괴 로컬 폴백 플러그인을 추가하고 `save/` 폴더 포터블 경로 및 암호화 리소스 아카이빙을 정리해줘.",
            "NW.js" => "엔진별(NW.js): `package.nw` 내부 JS/JSON의 원격 API 호출과 `nw.App.dataPath` 세이브 경로를 분석해 로컬 스텁/리플레이로 대체해줘.",
            _ => null
        };

        var hints = new List<string>
        {
            "네트워크·플랫폼·저장소 탐색: 네트워크 API(`WinHTTP`, `WinINet`, `Winsock`, `HttpClient`, `WebClient`), 플랫폼/DLC 확인(`SteamAPI`, `steam_api64.dll`, `BIsDlcInstalled`, `BIsSubscribedApp`, `EOSSDK`), 기간 만료(`GetSystemTime`, `DateTime.UtcNow`), 로컬 설정/캐시 경로(`%APPDATA%`, `%LOCALAPPDATA%`, 레지스트리)를 식별해줘.",
            "로컬 폴백 설계: Steam 연동 바이너리는 **Goldberg Emulator**(`steam_settings\\steam_appid.txt`, `DLC.txt`, `offline.txt`, `local_save.txt`, 구형 호환 `steam_interfaces.txt`) → **Steamless / ColdClientLoader** → API 후킹 순서로 오프라인 에뮬레이션을 적용하고, 오프라인 초기화 분기와 로컬 파일/리플레이 서버 대체 경로를 구성해 단절 환경에서도 실행되게 해줘."
        };
        if (engineSpecific != null) hints.Add(engineSpecific);
        return hints;
    }
}
