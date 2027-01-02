// 허수딜 기록. 캐릭터의 이름표마다 마지막 것과 바로 앞의 것을 두고 이 브라우저에만 둔다. 읽고 셈하는 것은 서버(DummyInput.cs)가 하고 저장하지 않는다.
// choices.js 는 아는 것만 골라 저장하므로, 배포 전부터 열려 있던 창이 지우지 않게 따로 둔다.

export const STORED = "dummies";

const isObject = value => typeof value === "object" && value !== null && !Array.isArray(value);

function read() {
    try {
        const saved = JSON.parse(localStorage.getItem(STORED));
        if (isObject(saved)) return saved;
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    return {};
}

/** 그 캐릭터의 기록 { damage, time, date, state }. 앞의 둘은 적은 글자 그대로이고 state 는 서버가 준 그때의 스탯이다. 없거나 깨졌으면 없다. */
export function dummyOf(label) {
    const record = read()[label];
    const isWhole = isObject(record) && ["damage", "time", "date"].every(name => typeof record[name] === "string");
    return isWhole ? record : undefined;
}

/** 바로 앞의 기록을 두는 이름. 기록 안에 넣으면 배포 전부터 열려 있던 창이 저장할 때 지운다. */
const beforeName = label => `${label} before`;

/** 그 기록의 바로 앞의 것. 앞의 창이 기록만 지워 혼자 남은 것은 없는 것이다. */
export const beforeOf = label => dummyOf(label) && dummyOf(beforeName(label));

/** 같은 캐릭터의 이름표가 from 에서 to 로 바뀌었을 때 기록을 옮긴다. 이미 있으면 둘 다 그대로 둔다. */
export function moveDummy(from, to) {
    const record = dummyOf(from);
    if (record && !dummyOf(to) && saveDummy(to, record, beforeOf(from))) saveDummy(from, undefined);
}

/** record 가 없으면 지운다. before 는 바로 앞의 기록이다. 저장하지 못했으면 거짓이다. */
export function saveDummy(label, record, before) {
    try {
        localStorage.setItem(STORED, JSON.stringify({ ...read(), [label]: record, [beforeName(label)]: before }));
        return true;
    } catch {
        return false;
    }
}
