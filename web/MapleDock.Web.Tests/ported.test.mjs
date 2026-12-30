// 웹에 옮겨 적은 데스크톱의 파일이 바뀌면 알린다. 무엇이 달라졌는지는 가리지 못해, 옮길 것이 없는 수정에도 실패한다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import fs from "node:fs";
import { test } from "node:test";

const ROOT = new URL("../../", import.meta.url);
/** 데스크톱의 파일, 마지막으로 맞춰 본 값, 옮겨 적은 웹의 파일(web/MapleDock.Web 아래)과 그 규칙. */
const PORTED = [
    ["windows/MapleDock.App/Characters/BannerLayout.cs", "164aadd98021bb0e", "wwwroot/banner.js: 배너의 자리"],
    ["windows/MapleDock.App/Characters/BannerModel.cs", "257f6a936ff3ba11", "Components/CharacterBanner.razor: 배너에 적는 글"],
    ["windows/MapleDock.App/Characters/CharacterBanner.axaml", "a930c99f4859b829", "Components/CharacterBanner.razor, wwwroot/character.css: 배너의 화면"],
    ["windows/MapleDock.App/Characters/CharacterBanner.axaml.cs", "90e7e95c2a4e1f8a", "wwwroot/banner.js, wwwroot/character.css: 배너의 배경과 흰 막"],
    ["windows/MapleDock.App/Characters/CharacterModel.cs", "d4c798f445afd984", "wwwroot/scheduler.js: 일정을 다시 받는 때, wwwroot/character.js 와 wwwroot/day.js: 이날 보기"],
    ["windows/MapleDock.App/Characters/CharacterPickerModel.cs", "4095e5aadf95b1ca", "wwwroot/looks.js: 카드의 그림을 받는 규칙"],
    ["windows/MapleDock.App/Characters/CharacterPickerView.axaml", "7227541c7beced9d", "Components/CharacterPicker.razor, wwwroot/character.css: 고르기의 화면"],
    ["windows/MapleDock.App/Characters/CharacterPickerView.axaml.cs", "2d9fd8535b977cfb", "wwwroot/character.css: 한 줄에 놓는 카드의 수"],
    ["windows/MapleDock.App/Characters/CharacterSprite.cs", "51617a8d78979857", "wwwroot/banner.js: 그림에서 캐릭터가 차지하는 자리"],
    ["windows/MapleDock.App/Characters/CharacterView.axaml", "79837ec562e2059b", "Components/Home.razor, wwwroot/app.css: 탭 줄과 알림"],
    ["windows/MapleDock.App/Characters/CharacterView.axaml.cs", "e01900202d57397c", "wwwroot/tabs.js: 탭 줄의 글자 폭"],
    ["windows/MapleDock.App/Characters/ExperienceBar.axaml", "1e125a7ebbbebb89", "Components/ExperienceBar.razor, wwwroot/character.css: 경험치 바의 화면"],
    ["windows/MapleDock.App/Characters/ExperienceBar.axaml.cs", "bd5f267738f1bf12", "Components/ExperienceBar.razor: 경험치 바의 열 칸"],
    ["windows/MapleDock.App/Characters/Shell.axaml", "0334b7cfb988b5ea", "Components/Home.razor, wwwroot/app.css: 사이드바"],
    ["windows/MapleDock.App/Characters/SidebarItem.cs", "b8e3f7f5b5600529", "Components/CharacterPicker.razor, wwwroot/picker.js: 월드와 캐릭터의 이름"],
    ["windows/MapleDock.App/Characters/TabBarFit.cs", "3835669e897cfdd7", "wwwroot/tabs.js: 탭 줄이 줄어드는 차례"],
    ["windows/MapleDock.App/Dummy/DummyModel.cs", "82c8e3922a754ad8", "wwwroot/dummy-damage.js: 받는 규칙과 상태 줄의 글"],
    ["windows/MapleDock.App/Dummy/DummyView.axaml", "3069ec35bcaee5de", "Components/DummyDamagePage.razor, Components/DummyResult.razor, wwwroot/app.css, wwwroot/character.css: 허수딜의 화면"],
    ["windows/MapleDock.App/Dummy/DummyView.axaml.cs", "eeec7f679c25718a", "wwwroot/app.css: 두 칸을 나란히 두는 폭(700)"],
    ["windows/MapleDock.App/Enhancement/EnhancementModel.cs", "7c753a099927c487", "wwwroot/enhancement.js: 강화 통계의 문구와 버튼"],
    ["windows/MapleDock.App/Enhancement/EnhancementView.axaml", "4e97c5dfb28b30c0", "Components/EnhancementPage.razor, wwwroot/app.css: 강화 통계의 화면"],
    ["windows/MapleDock.App/Enhancement/EnhancementView.axaml.cs", "993c4c91a5b3e2f9", "wwwroot/app.css: 표 둘을 나란히 두는 폭"],
    ["windows/MapleDock.App/Equipment/EquipmentModel.cs", "5b48b4390dfca5fa", "Components/EquipmentPage.razor, Components/PresetPanel.razor, wwwroot/equipment.js: 장비의 고르기와 문구"],
    ["windows/MapleDock.App/Equipment/EquipmentView.axaml", "be3ffbbc92eafd52", "Components/EquipmentPage.razor, Components/ItemPanel.razor, wwwroot/character.css: 장비의 화면"],
    ["windows/MapleDock.App/Equipment/EquipmentView.axaml.cs", "ac18f27c6d560487", "wwwroot/equipment.js: 화살표로 옮겨 가는 칸, wwwroot/character.css: 상세를 아래로 내리는 폭"],
    ["windows/MapleDock.App/Growth/BackfillRunner.cs", "cd3644c9c41adb8b", "wwwroot/records.js: 기록 채우기의 차례와 알림"],
    ["windows/MapleDock.App/Growth/GrowthModel.cs", "5704e9aaff69d773", "GrowthModel.cs, wwwroot/growth.js: 성장의 상태와 요약"],
    ["windows/MapleDock.App/Growth/GrowthView.axaml", "a74fa0c2be492d64", "Components/GrowthPage.razor, wwwroot/character.css: 성장의 화면"],
    ["windows/MapleDock.App/Growth/LineChart.cs", "6979668fa3f805eb", "Trend.cs, Components/TrendChart.razor: 차트의 눈금과 점 솎기"],
    ["windows/MapleDock.App/Hexa/ExpirationModel.cs", "4b06ecb17427190a", "Components/ExpirationPage.razor, wwwroot/expiration.js: 만료의 종류와 색"],
    ["windows/MapleDock.App/Hexa/ExpirationView.axaml", "68655d89a64ecbe5", "Components/ExpirationPage.razor, wwwroot/character.css: 만료의 화면"],
    ["windows/MapleDock.App/Hexa/HexaModel.cs", "8420d52d6b76053a", "Components/HexaPage.razor: HEXA 의 구역"],
    ["windows/MapleDock.App/Hexa/HexaView.axaml", "ff2b3df84cc39411", "Components/HexaPage.razor, wwwroot/character.css: HEXA 의 화면"],
    ["windows/MapleDock.App/Hexa/LoadoutModel.cs", "629b4a84ecab9688", "Components/LoadoutPage.razor: 세팅이 비었을 때의 안내, wwwroot/character.js: 유니온 버튼의 글"],
    ["windows/MapleDock.App/Hexa/LoadoutView.axaml", "72f5b3133b77d7c6", "Components/LoadoutPage.razor, wwwroot/character.css: 세팅의 화면"],
    ["windows/MapleDock.App/Hexa/LoadoutView.axaml.cs", "7fe183c1c42950b9", "wwwroot/character.css: 상승량을 이름 아래로 내리는 폭"],
    ["windows/MapleDock.App/Hexa/SchedulerModel.cs", "951fd8e2318b8908", "wwwroot/scheduler.js, Components/SchedulerPage.razor: 거르기와 끝낸 수"],
    ["windows/MapleDock.App/Hexa/SchedulerView.axaml", "3d09151b91d77bf0", "Components/SchedulerPage.razor, wwwroot/character.css: 일정의 화면"],
    ["windows/MapleDock.App/Hexa/SymbolsView.axaml", "e0fcd455dd972256", "Components/SymbolsPage.razor, wwwroot/character.css: 심볼의 화면"],
    ["windows/MapleDock.App/Hexa/UnionView.axaml", "5c4bc52831d8c391", "Components/UnionSection.razor, Components/UnionPresetCards.razor, wwwroot/character.css: 유니온의 화면"],
    ["windows/MapleDock.App/History/HistoryModel.cs", "10202b9818e58a91", "HistoryModel.cs, wwwroot/history.js: 기록의 거르기와 줄 수"],
    ["windows/MapleDock.App/History/HistoryView.axaml", "240f0d2d38e3c008", "Components/HistoryPage.razor, wwwroot/character.css: 기록의 화면"],
    ["windows/MapleDock.App/History/HistoryView.axaml.cs", "99042fed6af4e30b", "wwwroot/character.css: 바뀐 것의 이름을 아랫줄로 내리는 폭"],
    ["windows/MapleDock.App/Listing/ListingModel.cs", "0a083863bc6a1dcc", "wwwroot/listing.js, Components/ListingPage.razor: 숫자 검사, 따라가기, 칸의 이름"],
    ["windows/MapleDock.App/Listing/ListingView.axaml", "659e246252441273", "Components/ListingPage.razor, wwwroot/app.css: 매물의 화면"],
    ["windows/MapleDock.App/MainModel.cs", "eaa9c5ee22556039", "wwwroot/choices.js: 월드와 캐릭터의 순서"],
    ["windows/MapleDock.App/News/NewsModel.cs", "ea2b0af0291b15fa", "wwwroot/news.js: 소식을 다시 받는 때와 알림"],
    ["windows/MapleDock.App/News/NewsView.axaml", "8209cc0e0924d261", "Components/NewsPage.razor, wwwroot/app.css: 소식의 화면"],
    ["windows/MapleDock.App/News/NewsView.axaml.cs", "44789bc26a87287e", "wwwroot/app.css: 업데이트와 공지를 위아래로 쌓는 폭"],
    ["windows/MapleDock.App/Overview/OverviewView.axaml", "8d017463379cd5f8", "Components/OverviewPage.razor, wwwroot/character.css: 개요의 화면"],
    ["windows/MapleDock.App/Potions/PotionPicker.axaml", "33df467c30dd0e0f", "Components/PotionPicker.razor, wwwroot/character.css: 물약 칸의 화면"],
    ["windows/MapleDock.App/Potions/PotionPickerModel.cs", "764f573bb1c22fad", "wwwroot/scheduler.js: 물약이 저절로 꺼진 까닭의 글"],
    ["windows/MapleDock.App/Settings/KeyNotice.axaml", "65c6be0d309a3192", "Components/Home.razor, wwwroot/app.css: 키 화면의 안내"],
    ["windows/MapleDock.App/Settings/KeySetupView.axaml", "cad500f7ad7de252", "Components/Home.razor, wwwroot/app.css: 키 화면"],
    ["windows/MapleDock.App/Shared/ErrorMessage.cs", "02c5eb06a953d19a", "wwwroot/nexon.js: 오류의 문구"],
    ["windows/MapleDock.App/Shared/GameDateText.cs", "6548ce8c009067f1", "wwwroot/character.js: 날짜 줄(longText)"],
    ["windows/MapleDock.App/Shared/GuideView.axaml", "32ac65e5085e1fed", "Components/Guide.razor, wwwroot/app.css: 빈 화면의 안내"],
    ["windows/MapleDock.App/Shared/PresetChoice.cs", "b2daa923efee95bd", "Components/PresetChoices.razor, wwwroot/growth.js: 프리셋 고르기"],
    ["windows/MapleDock.App/Shared/PresetChoiceView.axaml", "b5cef90bdc6dc6a5", "Components/PresetChoices.razor, wwwroot/character.css: 프리셋 고르기의 화면"],
    ["windows/MapleDock.App/Shared/Theme.axaml", "79aa3582f59b8bcf", "wwwroot/app.css: 버튼과 글자의 모양"],
    ["windows/MapleDock.App/Shared/ThemeBrushes.cs", "84924492fe85836d", "Components/HistoryPage.razor: 증감의 색"],
    ["windows/MapleDock.App/Skills/SkillsModel.cs", "92b60713ed7cddc5", "wwwroot/skills.js: 스킬 고르기와 검색"],
    ["windows/MapleDock.App/Skills/SkillsView.axaml", "ac9eaaf8e9f14599", "Components/SkillsPage.razor, wwwroot/character.css: 스킬의 화면"],
    ["windows/MapleDock.App/Skills/SkillsView.axaml.cs", "61933ee29a4a2d03", "wwwroot/skills.js: 묶음을 고르면 맨 위로, wwwroot/character.css: 설명을 아래로 내리는 폭"],
    ["windows/MapleDock.App/WeeklyBoss/WeeklyBossModel.cs", "790146a0529dc70b", "wwwroot/weekly-boss.js: 일정을 받는 규칙과 줄의 차례"],
    ["windows/MapleDock.App/WeeklyBoss/WeeklyBossView.axaml", "cd56b109e7879a4b", "Components/WeeklyBossPage.razor, Components/WeeklyBossRow.razor, wwwroot/character.css: 주간 보스의 화면"],
    ["windows/MapleDock.App/WeeklyBoss/WeeklyBossView.axaml.cs", "527e2207eaa288d1", "wwwroot/character.css: 남은 보스를 아랫줄로 내리는 폭"],
    ["windows/MapleDock.Core/Models/EnhancementPage.cs", "10e96c98c69efa7b", "wwwroot/enhancement-history.js: 강화 이력을 읽는 규칙"],
    ["windows/MapleDock.Core/Models/GameDate.cs", "8d9d2d024688fefd", "wwwroot/scheduler.js: 주간 보스의 한 주(isSameBossWeek)"],
    ["windows/MapleDock.Core/Models/Statistics/OfficialOdds.cs", "9d6c76b4d7c46cbb", "wwwroot/enhancement-history.js: 견주는 때와 확률을 찾는 규칙"],
    ["windows/MapleDock.Core/Models/Statistics/UsualRange.cs", "3afee3b5b79a1c3a", "wwwroot/enhancement-history.js: 보통 범위의 셈"],
    ["windows/MapleDock.Core/OpenApi/CallLimiter.cs", "a6f0aa236cc41168", "wwwroot/nexon.js: 호출의 간격과 하루의 몫"],
    ["windows/MapleDock.Core/OpenApi/HttpTransport.cs", "2f8f06935bc95137", "wwwroot/nexon.js: 응답을 기다리는 시간"],
    ["windows/MapleDock.Core/OpenApi/OpenApiClient.cs", "b986ffb2135b9fe4", "wwwroot/nexon.js: 오류를 가리고 다시 부르는 규칙"],
    ["windows/MapleDock.Core/OpenApi/OpenApiException.cs", "73ce28bee84a41dc", "wwwroot/nexon.js: 넥슨의 오류 코드"],
    ["windows/MapleDock.Core/Storage/BackfillPlan.cs", "f9be2ace9e1035d3", "GrowthModel.cs, wwwroot/days.js: 채울 날과 없는 날로 믿는 기간"],
    ["windows/MapleDock.Core/Storage/DaySummary.cs", "7b0a36c693ef3132", "wwwroot/records.js: 기록에 남기는 필드(KEPT)"],
    ["windows/MapleDock.Core/Storage/Enhancement.cs", "e4c7cfd3b6e7d1b5", "wwwroot/enhancement-history.js: 강화 이력을 세는 규칙"],
    ["windows/MapleDock.Core/Storage/GearItem.cs", "dbf3277f1c523469", "wwwroot/records.js: 기록에 남기는 장비의 필드(KEPT)"],
    ["windows/MapleDock.Core/Storage/SavedCharacter.cs", "a98ed46078776b50", "Components/CharacterPicker.razor: 캐릭터의 순서"],
    ["windows/MapleDock.Core/Sync/SnapshotLoader.cs", "c5093e4233bbe485", "wwwroot/records.js: 하루를 채우는 규칙, wwwroot/enhancement-history.js: 이력을 받는 규칙"],
    ["windows/MapleDock.Core/Bosses/Potion.cs", "cb20aa3690b8ce9d", "wwwroot/scheduler.js: 물약을 켜고 끄는 규칙"],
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
