// 날짜별 기록을 이 브라우저(IndexedDB)에 둔다. 저장을 아는 곳은 이 파일뿐이다. 캐릭터는 이름표(choices.js 의 labelOf)로만 가리고 키, ocid, 이름은 넣지 않는다.

const STORE = "days";
/** 줄에 남기는 필드(records.js)를 바꾸면 올린다. 줄인 줄에서는 새 값을 되살릴 수 없어 비우고 다시 받는다. */
const VERSION = 1;
/** 넥슨은 받은 자료를 30일 안에 갱신하도록 요구한다. */
const PERIOD = 30 * 24 * 60 * 60 * 1000;

let database;
/** 저장하지 못한 줄. 창을 닫으면 사라진다. */
const unsaved = new Map();
const keyOf = ({ label, date }) => `${label} ${date}`;

const open = () => database ??= new Promise((resolve, reject) => {
    const request = indexedDB.open("maple-dock", VERSION);
    request.onupgradeneeded = () => {
        if (request.result.objectStoreNames.contains(STORE)) request.result.deleteObjectStore(STORE);
        request.result.createObjectStore(STORE, { keyPath: ["label", "date"] }).createIndex("received", "received");
    };
    request.onsuccess = () => {
        // 새 버전을 여는 다른 창을 막지 않는다.
        request.result.onversionchange = () => request.result.close();
        resolve(request.result);
    };
    request.onerror = () => reject(request.error);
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

const isExpired = ({ received }, now) => !(now - received < PERIOD);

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

export async function putDay(day) {
    try {
        await run("readwrite", store => store.put(day));
        unsaved.delete(keyOf(day));
    } catch {
        // 저장소가 막혔거나 가득 찼다.
        unsaved.set(keyOf(day), day);
    }
}

export const hasUnsaved = () => unsaved.size > 0;

/** 30일이 지난 줄을 지운다. */
export const dropExpired = () => run("readwrite", store => {
    const request = store.index("received").getAllKeys(IDBKeyRange.upperBound(Date.now() - PERIOD));
    request.onsuccess = () => request.result.forEach(key => store.delete(key));
});

/** 모든 캐릭터의 기록을 지운다. 지우지 못했으면 오류를 던진다. */
export async function clearDays() {
    unsaved.clear();
    // 저장소를 열 수 없으면 지울 것도 없다.
    if (await open().catch(() => undefined)) await run("readwrite", store => store.clear());
}
