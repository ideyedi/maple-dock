// 웹에 옮겨 적은 데스크톱의 파일이 바뀌면 알린다. 무엇이 달라졌는지는 가리지 못해, 옮길 것이 없는 수정에도 실패한다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import fs from "node:fs";
import { test } from "node:test";

const ROOT = new URL("../../", import.meta.url);
/** 데스크톱의 파일, 마지막으로 맞춰 본 값, 옮겨 적은 웹의 파일(web/MapleDock.Web 아래)과 그 규칙. */
const PORTED = [
    ["windows/MapleDock.App/Characters/BannerLayout.cs", "bea52d7809f24335", "wwwroot/banner.js: 배너의 자리"],
    ["windows/MapleDock.App/Characters/CharacterModel.cs", "5c31e8f90fe0b3d4", "wwwroot/scheduler.js: 일정을 다시 받는 때, wwwroot/character.js 와 wwwroot/day.js: 이날 보기"],
    ["windows/MapleDock.App/Characters/CharacterPickerModel.cs", "1e91b90753c098e1", "wwwroot/looks.js: 카드의 그림을 받는 규칙"],
    ["windows/MapleDock.App/Characters/TabBarFit.cs", "c98d54ba71d5ed06", "wwwroot/tabs.js: 탭 줄이 줄어드는 차례"],
    ["windows/MapleDock.App/Enhancement/EnhancementModel.cs", "ed3cf4ea96f4b83d", "wwwroot/enhancement.js: 강화 통계의 문구와 버튼"],
    ["windows/MapleDock.App/Enhancement/EnhancementView.axaml.cs", "972f033cd5de90b4", "wwwroot/app.css: 표 둘을 나란히 두는 폭"],
    ["windows/MapleDock.App/Equipment/EquipmentView.axaml.cs", "c5d7bbc2d418e28b", "wwwroot/app.css: 상세를 아래로 내리는 폭"],
    ["windows/MapleDock.App/Growth/BackfillRunner.cs", "e420566c2bedd538", "wwwroot/records.js: 기록 채우기의 차례와 알림"],
    ["windows/MapleDock.App/Growth/GrowthModel.cs", "abd4d47cdf5ef268", "GrowthModel.cs, wwwroot/growth.js: 성장의 상태와 요약"],
    ["windows/MapleDock.App/Growth/LineChart.cs", "b86097fa957d477b", "Trend.cs, Components/TrendChart.razor: 차트의 눈금과 점 솎기"],
    ["windows/MapleDock.App/Hexa/ExpirationModel.cs", "eede1bbd62602287", "Components/ExpirationPage.razor, wwwroot/expiration.js: 만료의 종류와 색"],
    ["windows/MapleDock.App/Hexa/HexaModel.cs", "853b06f3e278f07b", "Components/HexaPage.razor: HEXA 의 구역"],
    ["windows/MapleDock.App/Hexa/SchedulerModel.cs", "f20c308e1b63dd41", "wwwroot/scheduler.js, Components/SchedulerPage.razor: 거르기와 끝낸 수"],
    ["windows/MapleDock.App/History/HistoryModel.cs", "c15b7cbf3269a85a", "HistoryModel.cs, wwwroot/history.js: 기록의 거르기와 줄 수"],
    ["windows/MapleDock.App/History/HistoryView.axaml.cs", "99042fed6af4e30b", "wwwroot/app.css: 바뀐 것의 이름을 아랫줄로 내리는 폭"],
    ["windows/MapleDock.App/MainModel.cs", "0ba0eb05188293d0", "wwwroot/choices.js: 월드와 캐릭터의 순서"],
    ["windows/MapleDock.App/Shared/GameDateText.cs", "6548ce8c009067f1", "wwwroot/character.js: 날짜 줄(longText)"],
    ["windows/MapleDock.App/Shared/ThemeBrushes.cs", "666e57b2f8dc94f3", "Components/HistoryPage.razor: 증감의 색"],
    ["windows/MapleDock.App/Skills/SkillsModel.cs", "26bbd810ad3112c8", "wwwroot/skills.js: 스킬 고르기와 검색, SkillFragments.cs: 묶음의 이름"],
    ["windows/MapleDock.App/Skills/SkillsView.axaml.cs", "340cbc5a2b44a623", "wwwroot/app.css: 설명을 아래로 내리는 폭"],
    ["windows/MapleDock.Core/Models/EnhancementPage.cs", "90dc61725ee160ed", "wwwroot/enhancement-history.js: 강화 이력을 읽는 규칙"],
    ["windows/MapleDock.Core/OpenApi/CallLimiter.cs", "6f3ecc3400276527", "wwwroot/nexon.js: 호출의 간격과 하루의 몫"],
    ["windows/MapleDock.Core/OpenApi/HttpTransport.cs", "2f8f06935bc95137", "wwwroot/nexon.js: 응답을 기다리는 시간"],
    ["windows/MapleDock.Core/OpenApi/OpenApiClient.cs", "b986ffb2135b9fe4", "wwwroot/nexon.js: 오류를 가리고 다시 부르는 규칙"],
    ["windows/MapleDock.Core/Storage/Enhancement.cs", "a2f44d9c5a32a9e1", "wwwroot/enhancement-history.js: 강화 이력을 세는 규칙"],
    ["windows/MapleDock.Core/Sync/SnapshotLoader.cs", "620f2447cae72150", "wwwroot/records.js: 하루를 채우는 규칙, wwwroot/enhancement-history.js: 이력을 받는 규칙"],
];

const read = path => fs.readFileSync(new URL(path, ROOT), "utf8");
/** 받은 기기에 따라 줄 끝이 CRLF 일 수 있다. */
const markOf = text => createHash("sha256").update(text.replaceAll("\r\n", "\n")).digest("hex").slice(0, 16);

for (const [path, mark, places] of PORTED) {
    test(`옮겨 적은 ${path.split("/").pop()} 가 그대로다`, () => {
        const now = markOf(read(path));
        assert.equal(now, mark, `${path} 가 바뀌었습니다. 달라진 규칙이나 문구가 있으면 web/MapleDock.Web 에 옮기세요(${places}). 옮겼거나 옮길 것이 없으면 ported.test.mjs 에 적힌 이 파일의 값을 "${now}" 로 고칩니다. 갈래를 합치다 어긋났으면 합친 뒤에 다시 돌려 나온 값을 적습니다.`);
    });
}

test("줄 끝이 달라도 같게 센다", () => assert.equal(markOf("가\r\n나\r\n"), markOf("가\n나\n")));

test("옮겨 적은 파일만 바뀌어도 web.yml 이 돈다", () => {
    const lines = read(".github/workflows/web.yml").split(/\r?\n/).map(line => line.trim());
    for (const [path] of PORTED) {
        const covering = path.startsWith("windows/MapleDock.Core/") ? "windows/MapleDock.Core/**" : path;
        assert.equal(lines.filter(line => line === `- "${covering}"`).length, 2, `web.yml 의 pull_request 와 push 의 paths 에 모두 "${covering}" 를 넣으세요.`);
    }
});
