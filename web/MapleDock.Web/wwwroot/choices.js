// 즐겨찾기와 숨기거나 다시 보이게 한 캐릭터, 고른 월드, 주간 보스와 강화 통계에서 고른 것. 이 브라우저에만 두고 서버로 보내지 않는다.

export const STORED = "choices";
/** 이보다 레벨이 낮은 캐릭터는 처음부터 숨긴다. */
const LOW = 250;

/**
 * 골라 둔 것. 읽을 수 없으면 처음 상태다.
 * main 은 즐겨찾기 가운데 마지막에 본 것이다. 하나만 고르던 때(2026-12-28 전)에 저장했으면 favorites 가 없고 main 이 그 대표다.
 */
export function readChoices() {
    let saved;
    try {
        saved = JSON.parse(localStorage.getItem(STORED));
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    const text = value => typeof value === "string" ? value : "";
    const labels = value => new Set(Array.isArray(value) ? value : []);
    const main = text(saved?.main);
    return { world: text(saved?.world), main, favorites: labels(saved?.favorites ?? (main && [main])), hidden: labels(saved?.hidden), shown: labels(saved?.shown), weeklyBoss: labels(saved?.weeklyBoss), includesSoul: saved?.includesSoul === true };
}

/** 쓰지 못해도 화면은 계속 돈다. 바뀐 값은 창을 닫을 때까지 남는다. */
export function saveChoices({ world, main, favorites, hidden, shown, weeklyBoss, includesSoul }) {
    try {
        localStorage.setItem(STORED, JSON.stringify({ world, main, favorites: [...favorites], hidden: [...hidden], shown: [...shown], weeklyBoss: [...weeklyBoss], includesSoul }));
    } catch {
        // 저장소가 막혔거나 가득 찼다.
    }
}

/** 같은 캐릭터의 이름표가 from 에서 to 로 바뀌었을 때 고른 것을 옮긴다. 옮긴 것이 없으면 거짓이다. 다시 보이게 했으면 숨긴 것도 푼다. 주간 보스는 계정의 캐릭터만 골라 바뀌지 않는다. */
export function moveChoices(choices, from, to) {
    const { favorites, hidden, shown } = choices, wasShown = shown.delete(from), wasFavorite = favorites.delete(from), wasMain = choices.main === from;
    if (wasShown) {
        shown.add(to);
        hidden.delete(to);
    }
    if (wasFavorite) favorites.add(to);
    if (wasMain) choices.main = to;
    return wasShown || wasFavorite || wasMain;
}

/** 되돌릴 수 없는 이름표. ocid 에는 키의 일부가 들어 있을 수 있어 이것으로 저장한다. */
export async function labelOf(secret) {
    const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(secret));
    return Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
}

/** 숨길 캐릭터의 이름표. 레벨이 낮아도 즐겨찾기이거나 다시 보이게 했으면(shown) 숨기지 않는다. 계정에 낮은 것뿐이면 볼 것이 없어지므로 모두 보인다. 추가한 캐릭터는 숨기지 않는다. */
export function hiddenOf(characters, { favorites, hidden, shown }) {
    const own = characters.filter(({ isAdded }) => !isAdded), hidesLow = own.some(({ level }) => level >= LOW);
    return new Set(own.filter(({ label, level }) => hidden.has(label) || hidesLow && level < LOW && !favorites.has(label) && !shown.has(label)).map(({ label }) => label));
}

/** 월드와 순서는 데스크톱의 MainModel.Rebuild 와 같은 규칙이다. 데스크톱은 대표 하나만, 여기서는 즐겨찾기를 모두 앞에 둔다. characters 는 레벨 순이다. */
export function arrange(characters, choices) {
    const { world, favorites } = choices, hidden = hiddenOf(characters, choices);
    const visible = characters.filter(character => !hidden.has(character.label));
    const counts = new Map();
    for (const character of visible) counts.set(character.world, (counts.get(character.world) ?? 0) + 1);
    // 캐릭터가 많은 월드부터 둔다. 숨긴 캐릭터까지 모두 한 월드면 전체와 같으므로 그것만 둔다.
    const worlds = [...counts].map(([name, count]) => ({ name, count })).sort((a, b) => b.count - a.count || (a.name < b.name ? -1 : 1));
    if (characters.length === 0 || !characters.every(character => character.world === worlds[0]?.name)) worlds.unshift({ name: "", count: visible.length });

    const chosen = worlds.find(item => item.name === world) ?? worlds[0];
    const inWorld = character => chosen.name === "" || character.world === chosen.name;
    return {
        worlds,
        chosen,
        shown: visible.filter(inWorld).sort((a, b) => favorites.has(b.label) - favorites.has(a.label)),
        hidden: characters.filter(character => hidden.has(character.label) && inWorld(character)),
    };
}
