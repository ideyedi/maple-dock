// 화면 없이 도는 브라우저 쪽 규칙. node --test 로 돌린다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { full, thin } from "../MapleDock.Web/wwwroot/banner.js";
import { arrange, labelOf, moveChoices, readChoices, saveChoices } from "../MapleDock.Web/wwwroot/choices.js";
import { neighbor, watchGear } from "../MapleDock.Web/wwwroot/equipment.js";
import { fit } from "../MapleDock.Web/wwwroot/tabs.js";

const choices = change => ({ world: "", main: "", favorites: new Set(), hidden: new Set(), shown: new Set(), weeklyBoss: new Set(), includesSoul: false, ...change });
const character = (label, world, level = 260) => ({ label, world, level });
const summary = ({ worlds, chosen, shown, hidden }) => [
    worlds.map(({ name, count }) => `${name || "전체"}${count}`).join(" "), chosen.name, shown.map(({ label }) => label).join(""), hidden.map(({ label }) => label).join("")];
// 레벨 순이다.
const characters = [character("a", "루나"), character("b", "스카니아"), character("c", "크로아"), character("d", "스카니아"), character("e", "루나"), character("f", "스카니아")];

test("월드는 캐릭터가 많은 순서, 같으면 이름 순서이고 맨 앞은 전체다", () => {
    assert.deepEqual(summary(arrange(characters, choices())), ["전체6 스카니아3 루나2 크로아1", "", "abcdef", ""]);
    assert.deepEqual(summary(arrange([...characters, character("g", "크로아")], choices()))[0], "전체7 스카니아3 루나2 크로아2");
});

test("모두 한 월드면 그 월드만 둔다", () => {
    const one = [character("a", "루나"), character("b", "루나")];
    assert.deepEqual(summary(arrange(one, choices())), ["루나2", "루나", "ab", ""]);
    // 다른 월드에 숨긴 캐릭터가 있으면 거기로 갈 수 있게 전체를 둔다.
    assert.equal(summary(arrange([...one, character("c", "크로아")], choices({ hidden: new Set("c") })))[0], "전체2 루나2");
});

test("즐겨찾기가 모두 맨 앞이고 그 안과 나머지의 순서는 그대로다", () => {
    assert.equal(summary(arrange(characters, choices({ favorites: new Set("d") })))[2], "dabcef");
    assert.equal(summary(arrange(characters, choices({ favorites: new Set("feb"), main: "f" })))[2], "befacd", "별을 켠 차례나 마지막에 본 것과 상관없다");
    assert.equal(summary(arrange(characters, choices({ favorites: new Set("de"), world: "루나" })))[2], "ea");
});

test("숨긴 캐릭터는 수에서 빠지고 고른 월드의 것만 아래에 놓인다", () => {
    const hidden = new Set("abc");
    assert.deepEqual(summary(arrange(characters, choices({ hidden, world: "스카니아" }))), ["전체3 스카니아2 루나1", "스카니아", "df", "b"]);
    assert.deepEqual(summary(arrange(characters, choices({ hidden, world: "크로아" }))), ["전체3 스카니아2 루나1", "", "def", "abc"], "줄이 없어진 월드는 첫 줄로 바뀐다");
    assert.deepEqual(summary(arrange(characters, choices({ hidden: new Set("abcdef") }))), ["전체0", "", "", "abcdef"]);
});

test("레벨 250 미만은 즐겨찾기이거나 다시 보이게 했을 때만 보인다", () => {
    const mixed = [character("a", "루나", 250), character("b", "루나", 249), character("c", "루나", 200), character("d", "루나", 10), { ...character("e", "루나", 1), isAdded: true }];
    const placed = change => summary(arrange(mixed, choices(change))).slice(2);
    assert.deepEqual(placed(), ["ae", "bcd"], "추가한 e 는 레벨이 낮아도 보인다");
    assert.deepEqual(placed({ favorites: new Set("c"), shown: new Set("b") }), ["cabe", "d"]);
    assert.deepEqual(placed({ hidden: new Set("b"), shown: new Set("b") }), ["ae", "bcd"], "직접 숨긴 것이 먼저다");
    // 낮은 캐릭터뿐인 계정에서는 볼 것이 없어지지 않게 모두 보인다. 추가한 캐릭터는 세지 않는다.
    assert.deepEqual(summary(arrange([{ ...character("f", "루나", 280), isAdded: true }, ...mixed.slice(1)], choices())).slice(2), ["fbcde", ""]);
});

test("캐릭터가 없어도 돈다", () => assert.deepEqual(summary(arrange([], choices())), ["전체0", "", "", ""]));

test("저장소가 없거나 깨졌거나 막혀도 처음 상태로 돈다", () => {
    const stub = getItem => globalThis.localStorage = { getItem, setItem() { throw new Error("막힘"); } };
    for (const saved of [null, "", "{", "null", "[]", "3", '{"world":1,"main":{},"favorites":{},"hidden":"a","shown":7,"weeklyBoss":3,"includesSoul":"true"}']) {
        stub(() => saved);
        assert.deepEqual(readChoices(), choices(), `${saved}`);
    }
    stub(() => { throw new Error("막힘"); });
    assert.deepEqual(readChoices(), choices());
    saveChoices(choices());
});

test("골라 둔 것이 그대로 돌아온다", () => {
    let stored = null;
    globalThis.localStorage = { getItem: () => stored, setItem: (_, value) => stored = value };
    const saved = choices({ world: "루나", main: "a", favorites: new Set("ad"), hidden: new Set("bc"), shown: new Set("d"), weeklyBoss: new Set("ac"), includesSoul: true });
    saveChoices(saved);
    assert.deepEqual(readChoices(), saved);
});

test("이름표가 바뀌면 고른 것이 따라간다", () => {
    const moved = choices({ main: "a", favorites: new Set("ab"), hidden: new Set("z"), shown: new Set("a"), weeklyBoss: new Set("a") });
    assert.equal(moveChoices(moved, "a", "z"), true);
    assert.deepEqual(moved, choices({ main: "z", favorites: new Set("bz"), shown: new Set("z"), weeklyBoss: new Set("a") }));
    assert.equal(moveChoices(moved, "a", "z"), false);
    // 숨겨 둔 캐릭터를 다시 보이게 한 적이 없으면 숨긴 채 둔다.
    const kept = choices({ hidden: new Set("z") });
    assert.equal(moveChoices(kept, "a", "z"), false);
    assert.deepEqual(kept, choices({ hidden: new Set("z") }));
});

test("하나만 고를 수 있던 때의 대표는 즐겨찾기가 되고, 모두 끈 뒤에는 되살아나지 않는다", () => {
    let stored = '{"world":"","main":"a","hidden":[],"shown":[],"weeklyBoss":[],"includesSoul":false}';
    globalThis.localStorage = { getItem: () => stored, setItem: (_, value) => stored = value };
    assert.deepEqual(readChoices(), choices({ main: "a", favorites: new Set("a") }));
    saveChoices(choices({ main: "a" }));
    assert.deepEqual(readChoices().favorites, new Set());
});

test("이름표에 ocid 가 드러나지 않는다", async () => {
    const label = await labelOf("ocid-1");
    assert.match(label, /^[0-9a-f]{64}$/);
    assert.notEqual(label, await labelOf("ocid-2"));
});

test("배너의 글자, 얼굴, 내 캐릭터가 겹치지 않는다", () => {
    const body = { x: 104, y: 120, width: 92, height: 80 };
    for (let width = 280; width <= 1700; width += 7) {
        for (const name of [2, 6, 12]) {
            // 24 는 긴 직업과 길드에 조회 시각까지 적은 폭이다.
            for (const [face, dps, affiliation] of [{ x: .23, y: .58 }, { x: .42, y: .35 }, { x: .56, y: .36 }].flatMap(face => [[face, 0, 12], [face, 14, 12], [face, 14, 24]])) {
                const text = { name, affiliation, power: 6, dps };
                const layout = full(width, text, face, body);
                const { illustration, character } = layout;
                const seen = `${width} ${name} ${face.x} ${dps} ${affiliation}`;
                const faceLeft = illustration.x + (face.x - .14) * illustration.width;
                if (!layout.isStacked) {
                    assert.ok(illustration.x >= layout.textRight, `글자가 일러스트를 가림 ${seen}`);
                    assert.ok(faceLeft + .28 * illustration.width <= width, `얼굴이 잘림 ${seen}`);
                }
                assert.ok(dps || !layout.isTall, `예상 DPS 가 없으면 높이지 않음 ${seen}`);
                if (character) {
                    assert.ok(character.x + character.width <= faceLeft + 1, `캐릭터와 얼굴 ${seen}`);
                    if (character.zoom === 2) {
                        assert.ok(character.x >= layout.textRight, `글자와 캐릭터 ${seen}`);
                        assert.equal(character.y + character.height, layout.isTall ? 258 : 232, "발이 풀밭에 닿는다");
                    } else {
                        // 글자는 이 아래에서 시작한다. e2e 가 브라우저에서 확인한다.
                        assert.equal(character.y + character.height, layout.isStacked ? 96 : 88, "발이 글자 위에 있다");
                        assert.equal(layout.isTall, dps > 0, `글자 위에 서면 한 줄만큼 높임 ${seen}`);
                    }
                }
                if (width >= 328) assert.ok(character, `내 캐릭터가 섬 ${seen}`);
                assert.equal(full(width, text, face, null).character, null);
                const beside = thin(width, text, face).illustration;
                if (beside) assert.ok(beside.x + (face.x + .14) * beside.width <= width, `얇은 배너의 얼굴 ${seen}`);
            }
        }
    }
});

test("글자 위에 선 캐릭터는 모자가 높아도 머리가 잘리지 않는다", () => {
    const body = { x: 104, y: 112, width: 92, height: 88 };
    for (let width = 330; width <= 1000; width += 5) {
        const { character } = full(width, { name: 3, affiliation: 8, power: 6, dps: 14 }, { x: .42, y: .35 }, body);
        if (character?.zoom === 1) assert.ok(character.y >= 0, `${width} ${character.y}`);
    }
});

test("화살표는 빈 자리를 건너뛰고 줄 밖으로 나가지 않는다", () => {
    // 게임 장비창의 위 두 줄과 모르는 자리 하나.
    const cells = [true, false, true, false, true, true, true, true, false, true, true];
    const from = (at, ...keys) => keys.reduce((now, key) => neighbor(cells, now, `Arrow${key}`), at);
    assert.equal(from(0, "Right"), 2);
    assert.equal(from(4, "Right"), 4, "다음 줄로 넘어가지 않는다");
    assert.equal(from(5, "Left"), 5);
    assert.equal(from(9, "Left"), 7);
    assert.equal(from(6, "Up"), 6, "위가 비었고 그 위도 없다");
    assert.equal(from(0, "Down", "Down", "Down"), 10);
    assert.equal(from(10, "Right"), 10);
});

test("비었다는 말은 고른 프리셋의 칸을 따른다", () => {
    const covered = "한벌옷이 하의 자리까지 차지합니다.", empty = "하의 자리가 비어 있습니다.";
    // 하의 자리가 1번은 한벌옷에 덮였고, 2번은 비었고, 3번은 차 있다.
    const cells = [{ empty: covered }, { empty }, { item: "0" }].map(data => ({ dataset: { slot: "0", ...data } }));
    const presets = cells.map((cell, at) => ({ dataset: { preset: `${at + 1}` }, querySelectorAll: () => [cell] }));
    const message = { textContent: empty };
    const parts = { ".slot": cells, ".preset": presets, ".comparison": [{ dataset: { slot: "0" }, firstElementChild: message }] };
    let click;
    watchGear({ dataset: { preset: "1", slot: "0" }, querySelectorAll: selector => parts[selector] ?? [], addEventListener: (type, listener) => { if (type === "click") click = listener; } }, {});
    const shown = () => message.hidden ? "" : message.textContent;
    const choose = preset => {
        const button = { dataset: { preset }, matches: () => false };
        click({ target: { closest: () => button } });
        return shown();
    };
    assert.equal(shown(), covered);
    assert.deepEqual(["2", "3", "1"].map(choose), [empty, "", covered]);
});

test("장비를 다시 그려도 고른 칸과 프리셋이 남고, 고르지 않은 프리셋은 적용 중인 것을 따른다", () => {
    /** 프리셋 셋에 칸 둘. filled 는 장비가 있는 프리셋이다. */
    const draw = (active, filled, picks) => {
        const presets = ["1", "2", "3"].map(preset => ({ dataset: { preset }, cells: ["0", "1"].map(slot => ({ dataset: { slot, ...filled.includes(preset) ? { item: slot } : {} }, matches: () => false })), querySelectorAll() { return this.cells; } }));
        const cells = presets.flatMap(block => block.cells), listeners = {};
        watchGear({
            dataset: { preset: active, slot: "0" },
            querySelectorAll: selector => ({ ".preset": presets, ".slot": cells })[selector] ?? [],
            querySelector: selector => presets.find(block => selector.includes(`"${block.dataset.preset}"`)).cells.find(cell => cell.dataset.item),
            addEventListener: (type, listener) => listeners[type] = listener,
        }, picks);
        const press = dataset => listeners.click({ target: { closest: () => ({ dataset, matches: () => false }) } });
        const seen = () => presets.filter(block => !block.hidden).map(block => `${block.dataset.preset} ${block.cells.find(cell => cell.ariaChecked).dataset.slot}`).join();
        return { press, seen };
    };
    const picks = {}, first = draw("1", "123", picks);
    assert.equal(first.seen(), "1 0");
    first.press({ slot: "1" });
    assert.equal(draw("3", "123", picks).seen(), "3 1");
    first.press({ preset: "2" });
    assert.equal(draw("3", "123", picks).seen(), "2 1");
    const without = draw("3", "13", picks);
    assert.equal(without.seen(), "3 1", "고른 프리셋이 비었으면 이번만 적용 중인 것을 보인다");
    without.press({ slot: "0" });
    assert.equal(without.seen(), "3 0", "칸을 골라도 보던 프리셋이다");
    assert.equal(draw("3", "123", picks).seen(), "2 0");
});

test("칸을 누르면 상세로 밀되, 움직임 줄이기를 켰으면 바로 옮긴다", () => {
    const cell = { dataset: { slot: "0", item: "0" }, matches: selector => selector === ".slot" };
    const parts = { ".slot": [cell], ".preset": [{ dataset: { preset: "1" }, querySelectorAll: () => [cell] }] };
    let click, isReduced = false;
    const scrolled = [];
    globalThis.matchMedia = query => ({ matches: !query.includes("prefers-reduced-motion") || isReduced });
    try {
        watchGear({ dataset: { preset: "1", slot: "0" }, querySelector: () => ({ scrollIntoView: ({ behavior }) => scrolled.push(behavior) }), querySelectorAll: selector => parts[selector] ?? [], addEventListener: (type, listener) => { if (type === "click") click = listener; } }, {});
        for (isReduced of [false, true]) click({ target: { closest: () => cell } });
    } finally {
        delete globalThis.matchMedia;
    }
    assert.deepEqual(scrolled, ["smooth", "auto"]);
});

test("탭 줄은 버튼, 탭, 여백 차례로 줄어든다", () => {
    // TabBarFit.cs 의 시험(BannerTests.cs)과 같은 탭 열과 배지 하나. 웹에는 옥션 버튼이 없어 그만큼 좁은 폭에서 바뀌고, 데스크톱에 없는 폭이 한 단계 더 있다.
    const tabs = [24, 24, 24, 24, 34, 24, 24, 24, 24, 24];
    const steps = ["action-icons tab-icons tight edge", "action-icons tab-icons tight", "action-icons tab-icons", "action-icons", ""];
    const at = width => fit(width, tabs, 1, 64);
    assert.deepEqual([...new Set(Array.from({ length: 740 }, (_, index) => at(320 + index)))], steps);
    // 바뀌는 폭. 앞은 그 1px 아래다.
    for (const [index, width] of [384, 424, 735, 809].entries()) assert.deepEqual([at(width - 1), at(width)], [steps[index], steps[index + 1]]);
    assert.equal(fit(360, [24, 24], 0, 64), "", "탭 둘은 휴대폰에서도 줄이지 않는다");
});
