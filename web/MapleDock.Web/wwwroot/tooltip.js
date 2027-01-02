// 캡처에서 읽은 글자로 장비 설명 창의 옵션을 알아낸다. 화면과 글자 인식은 모른다(capture.js).
//
// 게임은 "마력 +440 (241 +95 +7 +97)" 처럼 적는다. 괄호 안은 기본, 스타포스, 주문서, 추가옵션 차례이고 붙지 않은 것은 빠져,
// 몇 번째인지로는 가리지 못한다. 추가옵션만 초록색이라 색으로 가린다.

const LABELS = { STR: "str", DEX: "dex", INT: "int", LUK: "luk", 올스탯: "allStat", 공격력: "attack", 마력: "magic", 방어력: "", 데미지: "", 점프력: "", 이동속도: "" };
/** 숫자로 잘못 읽기 쉬운 글자. ? 는 읽지 못한 숫자다. */
const DIGITS = { O: "0", o: "0", ㅁ: "0", D: "0", l: "1", I: "1", "|": "1", "?": "?" };
const digitOf = char => /[0-9]/.test(char) ? char : DIGITS[char];

/** 두 글이 몇 글자 다른가. */
function distance(a, b) {
    let row = Array.from({ length: b.length + 1 }, (_, i) => i);
    for (let i = 1; i <= a.length; i++) {
        const next = [i];
        for (let j = 1; j <= b.length; j++) next[j] = Math.min(row[j] + 1, next[j - 1] + 1, row[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
        row = next;
    }
    return row[b.length];
}

const nameOf = label => label.replace(/[^A-Za-z가-힣]/g, "");

/** 한 글자까지 틀린 이름을 가장 가까운 옵션으로 본다. 급수에 쓰지 않는 옵션은 "", 모르는 이름은 undefined 다. */
export function optionOf(label) {
    const name = nameOf(label);
    if (/[HM]P|최대|데미지/.test(name)) return "";
    const [[far, known], [next]] = Object.keys(LABELS).map(known => [distance(name, known), known]).sort((a, b) => a[0] - b[0]);
    return far <= 1 && far < next ? LABELS[known] : undefined;
}

const isAdded = colors => colors.filter(color => color === "added").length * 2 > colors.length;

/** 이어진 숫자마다 값과 색. 읽지 못한 글자가 끼면 값이 NaN 이다. 일부만 초록이면 어느 색인지 모르는 것으로 본다. */
function numbersIn(chars) {
    const numbers = [];
    let open;
    for (const { char, color } of chars) {
        const digit = digitOf(char);
        if (digit === undefined) {
            // 천 단위의 쉼표는 이어진 것으로 본다.
            if (char !== ",") open = undefined;
            continue;
        }
        if (!open) numbers.push(open = { text: "", colors: [] });
        open.text += digit;
        open.colors.push(color);
    }
    return numbers.map(({ text, colors }) => ({ value: Number(text), isAdded: isAdded(colors), isColored: colors.includes("added") ? isAdded(colors) : colors.includes("other") }));
}

/** % 를 숫자 두 개로 읽을 때가 있다. 올스탯은 두 자리가 되지 않는다. */
const percent = value => value > 99 ? Math.floor(value / 100) : value;

/**
 * 줄마다 글자와 그 색("added" 초록, "plain" 흰색, "other" 나머지)을 받는다.
 * options 는 옵션마다 { total, base, added, isSure } 다. 총합이 괄호 안의 합과 다르거나 추가옵션을 가리지 못하면 isSure 가 거짓이다.
 * unnamed 는 추가옵션이 있는데 이름을 읽지 못한 줄의 추가옵션, rows 는 옵션이 적힌 줄의 번호다.
 */
export function readTooltip(lines) {
    const rows = [];
    let level, isPast = false, isBelowArmor = false;
    for (const [row, chars] of lines.entries()) {
        const text = chars.map(({ char }) => char).join("");
        level ??= Number(text.match(/(?:Lv|레벨)\D{0,8}(\d{3})(?!\d)/i)?.[1]) || undefined;
        // 능력치 아래의 잠재능력에도 "DEX +12" 같은 줄이 있다. 줄 끝에는 창의 테두리나 옆 창의 글자가 딸려 오기도 한다.
        isPast ||= /스타포스|주문서|잠재/.test(text);
        // 괄호가 열려 있으면 닫는 괄호가 잘린 것이라 여기서 다루지 않는다.
        const [, plain, whole] = (!isPast && text.match(/^([^(+＋]*)[+＋]\s*(\d+)(?:\s[^\d+()%]*)?$/)) || [];
        if (plain && optionOf(plain)) {
            // 괄호가 없으면 기본 수치뿐이고 추가옵션은 없다.
            rows.push({ row, option: optionOf(plain), total: Number(whole), parts: [{ value: Number(whole), isAdded: false, isColored: false }] });
            continue;
        }
        const open = text.indexOf("("), close = text.indexOf(")", open);
        const [, label, total] = text.slice(0, Math.max(open, 0)).match(/^(.*?)[\s+:*＋]+([^\s+]+)\s*$/) ?? [];
        if (!label || !numbersIn([...total].map(char => ({ char }))).length) continue;
        const parts = numbersIn(chars.slice(open, close < 0 ? undefined : close));
        // "올스탯" 은 이름을 자주 잘못 읽는다. 짧은 이름에 % 로 붙는 옵션은 올스탯과 데미지뿐이다.
        const isPercent = text.includes("%", open);
        const option = optionOf(label) ?? (isPercent ? label.replace(/\s/g, "").length <= 4 ? "allStat" : undefined : isBelowArmor ? "" : undefined);
        // 방어력 아래에 % 없이 오는 것은 이름을 자주 잘못 읽는 이동속도와 점프력뿐이다.
        isBelowArmor ||= distance(nameOf(label), "방어력") <= 1;
        // 글자 하나가 여러 코드 단위인 이모지로 읽으면 번호가 밀리지만, 그런 줄은 합이 맞지 않는다.
        if (parts.length) rows.push({ row, option, total: numbersIn([...total].map(char => ({ char })))[0].value, parts });
    }
    const hasColors = rows.some(({ parts }) => parts.some(part => part.isColored));
    const options = {}, unnamed = [];
    for (const { option, total, parts } of rows) {
        const fix = option === "allStat" ? percent : value => value;
        const values = parts.map(part => fix(part.value));
        const sum = numbers => numbers.reduce((all, value) => all + value, 0);
        // 색이 없는 캡처는 넷이 다 있을 때만 마지막이 추가옵션이다.
        // 색이 있으면 기본 뒤의 숫자에는 모두 색이 있고, 넷이면 하나는 초록이다. 아니면 무엇이 가려 색을 놓친 것이다.
        const isFound = hasColors ? parts.slice(1).every(part => part.isColored) && (parts.length < 4 || parts.some(part => part.isAdded)) : parts.length === 4 || parts.length === 1;
        const added = hasColors ? sum(values.filter((_, i) => parts[i].isAdded)) : parts.length === 4 ? values[3] : 0;
        // 이보다 큰 추가옵션은 최대 HP 와 최대 MP 뿐이다.
        if (option === undefined && added > 0 && added < 300) unnamed.push(added);
        if (!option) continue;
        // 견주는 창이 옆에 있어 같은 이름이 또 나오면 먼저 나온 것을 쓴다.
        options[option] ??= { total: fix(total), base: values[0], added, isSure: isFound && fix(total) === sum(values) };
    }
    return { options, unnamed, level, rows: rows.map(({ row }) => row) };
}

/** 이보다 기본 공격력이 높으면 무기다. 추를 세는 160제와 200제 무기는 모두 넘고, 추가옵션이 붙는 다른 장비는 넘지 않는다. */
const WEAPON_POWER = 100;

/** 읽은 값을 칸의 값으로 바꾼다. doubts 는 확실하지 않은 칸, absent 는 캡처에 없어 0 으로 둔 칸, unread 는 읽지 못해 비운 칸이다. */
export function fieldsOf({ options, level }, stat, attack) {
    const power = options[attack];
    if (power?.base >= WEAPON_POWER) {
        return { kind: "weapon", values: { level: level ?? "", basic: power.base, added: power.added }, doubts: power.isSure ? [] : ["basic", "added"], absent: [], unread: level ? [] : ["level"] };
    }
    const found = { stat: options[stat], power, allStat: options.allStat };
    const names = Object.keys(found);
    return {
        kind: "gear",
        values: Object.fromEntries(names.map(name => [name, found[name]?.added ?? 0])),
        doubts: names.filter(name => found[name] && !found[name].isSure),
        absent: names.filter(name => !found[name]),
        unread: [],
    };
}

/** 읽은 뒤에 알릴 말. */
export function noteOf({ doubts, absent, unread }, unnamed, labels) {
    const list = names => names.map(name => labels[name]).join(", ");
    return [
        unread.length ? `${list(unread)}을 읽지 못했습니다. 직접 적어 주세요.` : "",
        doubts.length ? `또렷하게 읽지 못한 값이 있습니다(${list(doubts)}). 캡처와 견주어 고쳐 주세요.` : "읽은 값이 캡처와 같은지 확인해 주세요.",
        unnamed.length ? `이름을 읽지 못한 추가옵션(${unnamed.map(value => `+${value}`).join(", ")})이 있습니다.` : "",
        absent.length ? `찾지 못한 옵션은 0으로 두었습니다(${list(absent)}).` : "",
    ].filter(Boolean).join(" ");
}
