// 날짜별 기록을 이 브라우저(IndexedDB)에 둔다. 저장을 아는 곳은 이 파일뿐이다. 캐릭터는 이름표(choices.js 의 labelOf)로만 가리고 키, ocid, 이름은 넣지 않는다.

const STORE = "days";
/** 올리면 모든 줄을 비운다. 남기는 필드(records.js)를 더하는 것으로는 올리지 않는다. 방문자가 호출을 써서 받은 것이고, Core 는 없는 값을 모르는 것으로 본다. */
const VERSION = 1;
/** 넥슨은 받은 자료를 30일 안에 갱신하도록 요구한다. */
const PERIOD = 30 * 24 * 60 * 60 * 1000;

let database;
/** 저장하지 못한 줄. 창을 닫으면 사라진다. */
const unsaved = new Map();
const keyOf = ({ label, date }) => `${label} ${date}`;

/** 열지 못했거나 연결이 닫히면 잊어, 다음에 새로 연다. */
const forget = () => database = undefined;

const open = () => database ??= new Promise((resolve, reject) => {
    const request = indexedDB.open("maple-dock", VERSION);
    request.onupgradeneeded = () => {
        if (request.result.objectStoreNames.contains(STORE)) request.result.deleteObjectStore(STORE);
        request.result.createObjectStore(STORE, { keyPath: ["label", "date"] }).createIndex("received", "received");
    };
    request.onsuccess = () => {
        // 사이트 데이터를 지우면 브라우저가 닫는다.
        request.result.onclose = forget;
        // 새 버전을 여는 다른 창을 막지 않는다.
        request.result.onversionchange = () => {
            request.result.close();
            forget();
        };
        resolve(request.result);
    };
    request.onerror = () => reject(request.error);
}).catch(error => {
    forget();
    throw error;
});

async function run(mode, act) {
    const transaction = (await open()).transaction(STORE, mode);
    const request = act(transaction.objectStore(STORE));
    await new Promise((resolve, reject) => {
        transaction.oncomplete = resolve;
        transaction.onabort = () => reject(transaction.error);
    });
    return request?.result;
}

/** 앞선 시계로 받아 받은 때가 지금보다 뒤인 줄도 지난 것으로 본다. 언제 받았는지 알 수 없다. */
const isExpired = ({ received }, now) => !(received <= now && now - received < PERIOD);

/** 우리 서버가 풀지 못할 줄 하나 때문에 탭이 계속 열리지 않는 일이 없게 한다. 목록이어야 할 값은 목록이거나 비어 있다. */
export const isUsable = (day, now = Date.now()) => !isExpired(day, now) && /^\d{4}-\d\d-\d\d$/.test(day.date)
    && Object.values(day).every(value => typeof value !== "object" || value === null || Array.isArray(value));

/** 한 캐릭터의 기록을 날짜순으로 읽는다. 저장소를 열 수 없으면 이 창에서 받은 것만 있고, 열었는데 읽지 못하면 오류를 던진다. */
export async function readDays(label) {
    let saved = [];
    if (await open().catch(() => undefined)) {
        const rows = await run("readonly", store => store.getAll(IDBKeyRange.bound([label], [label, []])));
        saved = rows.filter(day => isUsable(day));
        if (saved.length < rows.length) await run("readwrite", store => rows.filter(day => !saved.includes(day)).forEach(day => store.delete([label, day.date])));
    }
    const days = new Map([...saved, ...[...unsaved.values()].filter(day => day.label === label)].map(day => [day.date, day]));
    return [...days.values()].sort((a, b) => a.date < b.date ? -1 : 1);
}

/** 하루의 기록. 아직 받지 않았으면 undefined 다. 저장소를 열 수 없을 때와 읽지 못할 때는 readDays 와 같다. */
export async function readDay(label, date) {
    const mine = unsaved.get(keyOf({ label, date }));
    if (mine || !await open().catch(() => undefined)) return mine;
    const saved = await run("readonly", store => store.get([label, date]));
    return saved && isUsable(saved) ? saved : undefined;
}

/** 한 줄을 쓴다. 더 받은 것이면 그것만 day 로, 받기 전에 읽어 둔 줄을 before 로 넘긴다. 다른 창이 그사이 같은 날에 써 둔 것은 before 보다 앞선다. */
export async function putDay(day, before) {
    const added = { ...unsaved.get(keyOf(day)), ...day };
    try {
        await run("readwrite", store => {
            store.get([day.label, day.date]).onsuccess = ({ target: { result: saved } }) => store.put({ ...before, ...saved && isUsable(saved) ? saved : {}, ...added });
        });
        unsaved.delete(keyOf(day));
    } catch {
        // 저장소가 막혔거나 가득 찼다.
        unsaved.set(keyOf(day), { ...before, ...added });
    }
}

export const hasUnsaved = () => unsaved.size > 0;

/** 30일이 지난 줄과 받은 때가 앞날인 줄을 지운다. */
export const dropExpired = () => run("readwrite", store => {
    const now = Date.now();
    for (const range of [IDBKeyRange.upperBound(now - PERIOD), IDBKeyRange.lowerBound(now, true)]) {
        store.index("received").getAllKeys(range).onsuccess = ({ target }) => target.result.forEach(key => store.delete(key));
    }
});

/** 브라우저가 저장소를 아예 막았는가. 이때는 저장한 적도 없다. */
function isBlocked() {
    try {
        return !indexedDB;
    } catch {
        return true;
    }
}

/** 모든 캐릭터의 기록을 지운다. 지우지 못했으면 오류를 던진다. */
export async function clearDays() {
    unsaved.clear();
    if (!isBlocked()) await run("readwrite", store => store.clear());
}
