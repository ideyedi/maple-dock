// 대표와 숨긴 캐릭터, 고른 월드, 주간 보스와 강화 통계에서 고른 것. 이 브라우저에만 두고 서버로 보내지 않는다.

const STORED = "choices";

/** 골라 둔 것. 저장된 값이 없거나 깨졌거나 읽을 수 없으면 처음 상태다. */
export function readChoices() {
    let saved;
    try {
        saved = JSON.parse(localStorage.getItem(STORED));
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    const text = value => typeof value === "string" ? value : "";
    const labels = value => new Set(Array.isArray(value) ? value : []);
    return { world: text(saved?.world), main: text(saved?.main), hidden: labels(saved?.hidden), weeklyBoss: labels(saved?.weeklyBoss), includesSoul: saved?.includesSoul === true };
}

/** 쓰지 못해도 화면은 계속 돈다. 바뀐 값은 창을 닫을 때까지 남는다. */
export function saveChoices({ world, main, hidden, weeklyBoss, includesSoul }) {
    try {
        localStorage.setItem(STORED, JSON.stringify({ world, main, hidden: [...hidden], weeklyBoss: [...weeklyBoss], includesSoul }));
    } catch {
        // 저장소가 막혔거나 가득 찼다.
    }
}

/** 저장하거나 다른 창에 알릴 때 쓰는, 되돌릴 수 없는 이름표. ocid 에는 키의 일부가 들어 있을 수 있어 그대로 저장하지 않는다. */
export async function labelOf(secret) {
    const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(secret));
    return Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
}

/** 데스크톱의 MainModel.Rebuild 와 같은 규칙이다. characters 는 레벨 순이고 하나 이상 있다. */
export function arrange(characters, { world, main, hidden }) {
    const visible = characters.filter(character => !hidden.has(character.label));
    const counts = new Map();
    for (const character of visible) counts.set(character.world, (counts.get(character.world) ?? 0) + 1);
    // 캐릭터가 많은 월드부터 둔다. 숨긴 캐릭터까지 모두 한 월드면 전체와 같으므로 그것만 둔다.
    const worlds = [...counts].map(([name, count]) => ({ name, count })).sort((a, b) => b.count - a.count || (a.name < b.name ? -1 : 1));
    if (!characters.every(character => character.world === worlds[0]?.name)) worlds.unshift({ name: "", count: visible.length });

    const chosen = worlds.find(item => item.name === world) ?? worlds[0];
    const inWorld = character => chosen.name === "" || character.world === chosen.name;
    return {
        worlds,
        chosen,
        shown: visible.filter(inWorld).sort((a, b) => (b.label === main) - (a.label === main)),
        hidden: characters.filter(character => hidden.has(character.label) && inWorld(character)),
    };
}
