// 캡처에서 읽은 글자로 추가옵션을 알아내는 규칙. 글자 인식은 하지 않는다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { agreed } from "../MapleDock.Web/wwwroot/capture.js";
import { fieldsOf, noteOf, optionOf, readTooltip } from "../MapleDock.Web/wwwroot/tooltip.js";

const COLORS = { g: "added", y: "other", p: "other" };
/** "LUK +100 (40 y+60)" 처럼 색을 앞에 적은 줄. 적지 않으면 흰색이다. */
const line = text => text.split(/(?=[gyp]\+)/).flatMap(part => {
    const color = COLORS[part[0]];
    return [...color ? part.slice(1) : part].map(char => ({ char, color: color && /[+\d%]/.test(char) ? color : "plain" }));
});
const read = (...lines) => readTooltip(lines.map(line));
const added = result => Object.fromEntries(Object.entries(result.options).map(([name, option]) => [name, option.added]));

test("추가옵션은 차례가 아니라 색으로 가린다", () => {
    const result = read("착용 레벨 Lv. 200", "STR +85 (40 y+45)", "LUK +168 (40 y+45 p+35 g+48)", "올스탯 +6% (0% g+6%)", "공격력 +19 (10 p+4 g+5)", "방어력 +500 (300 g+200)", "최대 HP +2400 (0 g+2400)");
    assert.deepEqual(added(result), { str: 0, luk: 48, allStat: 6, attack: 5 });
    assert.ok(Object.values(result.options).every(option => option.isSure));
    assert.deepEqual([result.level, result.unnamed, result.rows], [200, [], [1, 2, 3, 4, 5, 6]]);
});

test("합이 맞지 않으면 믿지 않는다", () => {
    assert.equal(read("LUK +168 (40 y+45 p+35 g+43)").options.luk.isSure, false);
    assert.equal(read("LUK +1?8 (40 y+45 p+35 g+48)").options.luk.isSure, false);
});

test("한 글자 잘못 읽은 이름은 알아본다", () => {
    assert.deepEqual(["LUK", "LUX", "공격럭", "마력", "방어력", "최대 MP", "올스텟", "데미지"].map(optionOf), ["luk", "luk", "attack", "magic", "", "", "allStat", ""]);
    assert.equal(optionOf("SAE"), undefined);
});

test("올스탯은 이름을 못 읽어도 % 로 안다", () => {
    assert.deepEqual(added(read("SAE +6% (0% g+6%)")), { allStat: 6 });
    assert.deepEqual(added(read("데미지 +6% (0% g+6%)", "보스 몬스터 공격 시 +30% (30% g+4%)")), {});
});

test("괄호가 없는 줄은 추가옵션이 없다", () => {
    const { options, unnamed, rows } = read("DEX +75 (5 y+40 p+18 g+12)", "공격력 +2", "』 마력 +2    | 펀", "점프력 +4 (0 g+4)", "이동속도 +4 (0 g+4)", "주문서 강화 6회 (추가 강화 불가)", "잠재능력 : 에픽", "LUK +12", "DEX +6%");
    assert.deepEqual([options.attack, options.magic].map(({ added, isSure }) => [added, isSure]), [[0, true], [0, true]]);
    assert.deepEqual([Object.keys(options), unnamed, rows], [["dex", "attack", "magic"], [], [0, 1, 2, 3, 4]]);
    assert.deepEqual(read("공격력 +58 C5 y+42 g+7)", "DEX +6 %").options, {});
});

test("닫는 괄호가 잘려도 추가옵션을 0 으로 보지 않는다", () => {
    const { luk, str, attack } = read("STR +85 (40 y+45)", "LUK +168 (40 y+45 p+35 g+48", "공격력 +19 (10 p+4 g+").options;
    assert.deepEqual([luk, str.isSure, attack.isSure], [{ total: 168, base: 40, added: 48, isSure: true }, true, false]);
    assert.equal(read("LUK +168 (40 y+45 p+35").options.luk.isSure, false);
    assert.deepEqual(read("LUK +168 C40 y+45 p+35 g+48").options, {}, "여는 괄호까지 잘못 읽으면 찾지 못한 것으로 둔다");
});

test("추가옵션의 초록색을 놓치면 합이 맞아도 믿지 않는다", () => {
    const luk = (...lines) => read("STR +85 (40 y+45)", ...lines).options.luk;
    assert.equal(luk("LUK +168 (40 y+45 p+35 +48)").isSure, false);
    assert.equal(luk("LUK +168 (40 y+45 p+35 y+48)").isSure, false, "넷이면 하나는 초록이다");
    assert.equal(luk("LUK +88 (40 +48)").isSure, false);
    const half = line("LUK +88 (40 g+48)");
    half.find(({ char, color }) => char === "4" && color === "added").color = "plain";
    assert.equal(readTooltip([line("STR +85 (40 y+45)"), half]).options.luk.isSure, false, "숫자 하나만 초록이다");
    assert.deepEqual(luk("LUK +168 (40 y+45 p+35 g+48)"), { total: 168, base: 40, added: 48, isSure: true });
});

test("이름을 읽지 못한 추가옵션은 따로 알린다", () => {
    assert.deepEqual(read("뷁뷁뷁 +50 (20 g+30)", "뷁뷁뷁 +2400 (0 g+2400)").unnamed, [30]);
    assert.deepEqual(read("뷁뷁뷁 +6 (2 g+4)", "방매력 +170 (100 y+70)", "DISSE +4 (0 g+4)", "SAE +6% (0% g+6%)", "뷁뷁뷁뷁뷁 +9% (0% g+9%)"), { options: { allStat: { total: 6, base: 0, added: 6, isSure: true } }, unnamed: [4, 9], level: undefined, rows: [0, 1, 2, 3, 4] });
});

test("색이 없는 캡처는 넷이 다 있을 때만 믿는다", () => {
    const { luk, str } = read("LUK +168 (40 +45 +35 +48)", "STR +85 (40 +45)").options;
    assert.deepEqual([luk.added, luk.isSure, str.added, str.isSure], [48, true, 0, false]);
});

test("견주는 창이 옆에 있으면 먼저 나온 것을 쓴다", () => {
    assert.deepEqual(added(read("LUK +60 (40 g+20)", "LUK +99 (40 g+59)")), { luk: 20 });
});

test("두 번 같게 읽어야 확실하다", () => {
    const right = { total: 120, base: 0, added: 113, isSure: true }, wrong = { ...right, added: 13 };
    assert.equal(agreed([right]).isSure, false);
    assert.deepEqual(agreed([wrong, right, right]), right);
    assert.equal(agreed([{ ...right, isSure: false }, { ...right, isSure: false }]).isSure, false);
});

test("기본 공격력이 높으면 무기로 본다", () => {
    const sure = (base, added) => ({ base, added, isSure: true });
    assert.deepEqual(fieldsOf({ options: { attack: sure(143, 44), luk: sure(60, 0) }, level: 160 }, "luk", "attack"), { kind: "weapon", values: { level: 160, basic: 143, added: 44 }, doubts: [], absent: [], unread: [] });
    assert.deepEqual(fieldsOf({ options: { attack: sure(143, 44) } }, "luk", "attack"), { kind: "weapon", values: { level: "", basic: 143, added: 44 }, doubts: [], absent: [], unread: ["level"] });
    // 다른 직업의 공격력이다.
    assert.equal(fieldsOf({ options: { attack: sure(143, 44) } }, "int", "magic").kind, "gear");
    assert.deepEqual(fieldsOf({ options: { attack: { base: 5, added: 7, isSure: false }, luk: sure(45, 60) } }, "luk", "attack"), { kind: "gear", values: { stat: 60, power: 7, allStat: 0 }, doubts: ["power"], absent: ["allStat"], unread: [] });
});

test("확실하지 않은 것과 0 으로 둔 것을 알린다", () => {
    const labels = { stat: "추가 LUK", power: "추가 공격력", allStat: "추가 올스탯", level: "요구 레벨" };
    assert.equal(noteOf({ doubts: [], absent: [], unread: [] }, [], labels), "읽은 값이 캡처와 같은지 확인해 주세요.");
    assert.equal(noteOf({ doubts: [], absent: [], unread: ["level"] }, [], labels), "요구 레벨을 읽지 못했습니다. 직접 적어 주세요. 읽은 값이 캡처와 같은지 확인해 주세요.");
    assert.equal(noteOf({ doubts: ["power"], absent: ["allStat"], unread: [] }, [30], labels), "또렷하게 읽지 못한 값이 있습니다(추가 공격력). 캡처와 견주어 고쳐 주세요. 이름을 읽지 못한 추가옵션(+30)이 있습니다. 찾지 못한 옵션은 0으로 두었습니다(추가 올스탯).");
});
