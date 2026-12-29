// 고르기의 캐릭터 목록. 계정의 캐릭터에 닉네임으로 추가한 캐릭터를 더해 그린다. 규칙은 CharacterLibrary.cs 와 같다.
import { labelOf } from "./choices.js";
import { render } from "./fragments.js";
import { callNexon, hasKey, messageOf, unreadable } from "./nexon.js";
import * as picker from "./picker.js";

/** 추가한 캐릭터를 두는 곳. 키를 지울 때 app.js 가 함께 지운다. ocid 가 들어 있어 키처럼 이 브라우저에만 둔다. */
const STORED = "added";
const NO_ACCOUNT = '{"account_list":[]}';
/** 서버는 한동안 부르지 않으면 꺼진다. 이보다 오래 다른 탭에 있다 돌아오면 미리 깨운다. */
const AWAY = 5 * 60 * 1000;

/** 닉네임을 넣는 칸. 목록을 다시 그려도 쓰던 글이 남게 처음 받은 것을 계속 쓴다. */
export let form;
/** 마지막으로 받은 계정의 목록. */
let account = NO_ACCOUNT;
/** 저장소가 막혔거나 가득 차 쓰지 못한 것. 창을 닫을 때까지 남는다. */
let unsaved;
/** 앞의 그리기. 늦게 온 옛 목록이 새것을 덮지 않게 차례로 그린다. */
let turn = Promise.resolve();
/** 키를 지우면 찾던 것을 끊는다. */
let closing = new AbortController();

/** 넥슨의 이름 그대로 { ocid, character_name, world_name, character_class, character_level } 이다. */
function readAdded() {
    if (unsaved) return unsaved;
    try {
        const saved = JSON.parse(localStorage.getItem(STORED));
        if (Array.isArray(saved)) return saved.filter(item => typeof item?.ocid === "string");
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    return [];
}

function saveAdded(added) {
    try {
        localStorage.setItem(STORED, JSON.stringify(added));
        unsaved = undefined;
    } catch {
        unsaved = added;
    }
}

const entryOf = (ocid, { character_name, world_name, character_class, character_level }) => ({ ocid, character_name, world_name, character_class, character_level });

/** 새로 받은 기본 정보에 맞춘다. 계정의 목록에는 없어 여기서 맞추지 않으면 옛 레벨이 남는다. */
const renew = (ocid, basic) => saveAdded(readAdded().map(item => item.ocid === ocid ? entryOf(ocid, basic) : item));

const remove = ocid => saveAdded(readAdded().filter(item => item.ocid !== ocid));

/** 목록을 그려 놓고, 놓인 캐릭터의 ocid 를 돌려준다. response 는 새로 받은 계정의 목록이고, 없으면 앞서 받은 것이다. */
export function fill(signal, response) {
    const filled = turn.then(() => draw(signal, response));
    turn = filled.catch(() => {});
    return filled;
}

async function draw(signal, response = account) {
    signal.throwIfAborted();
    const { account_list: accounts } = JSON.parse(response);
    if (!Array.isArray(accounts)) throw unreadable();
    const owned = new Set(accounts.flatMap(({ character_list: characters }) => characters ?? []).map(({ ocid }) => ocid));
    // 키를 바꿔 계정의 캐릭터가 된 것은 두 번 놓지 않는다.
    const added = readAdded().filter(({ ocid }) => !owned.has(ocid));
    const { numbered, ocids } = withoutIdentifiers({ account_list: [...accounts, { character_list: added }] });
    const [content, labels] = await Promise.all([render("characters", numbered, signal), Promise.all(ocids.map(labelOf))]);
    signal.throwIfAborted();
    account = response;
    place(content, ocids, labels, ocids.length - added.length);
    return ocids;
}

function place(content, ocids, labels, from) {
    const focused = form?.contains(document.activeElement) ? document.activeElement : undefined;
    if (!form) {
        form = content.querySelector(".add-character");
        form.addEventListener("submit", add);
    }
    picker.fill(content, ocids, labels, { from, renew, remove });
    // 먼저 옮기면 보던 목록의 높이가 바뀌어 자리가 밀린다. 목록이 비면 안내로 옮기는 것은 app.js 가 한다.
    document.querySelector("#picker .add-character")?.replaceWith(form);
    focused?.focus({ preventScroll: true });
}

/** ocid 에는 키의 뒷부분이 들어 있을 수 있다. 서버에는 번호로 바꿔 보내고 원래 값은 여기에만 둔다. 화면에 쓰지 않는 계정 식별자는 뺀다. */
function withoutIdentifiers(list) {
    const ocids = [];
    const numbered = JSON.stringify(list, (name, value) =>
        name === "account_id" ? undefined : name === "ocid" && value ? String(ocids.push(value) - 1) : value);
    return { numbered, ocids };
}

let leftAt;
let handlers;

/** onAdded 는 찾은 캐릭터를, onRejectedKey 는 키가 거절된 까닭을 받는다. */
export const watch = given => handlers = given;

/** 이미 목록에 있으면 그대로 두고, 숨겨 두었으면 다시 보인다. 목록에 같은 이름이 하나뿐이면 넥슨에 묻지 않는다. */
async function add(event) {
    event.preventDefault();
    const [input, button] = form.elements, error = form.querySelector(".error"), { signal } = closing;
    const name = input.value.trim();
    // disabled 로 끄면 키보드로 누른 자리를 잃는다.
    if (!name || button.ariaDisabled) return;
    error.textContent = "";
    const [listed, other] = picker.all().filter(character => character.name === name);
    if (listed && !other) {
        open(listed.label);
        return;
    }
    button.ariaDisabled = "true";
    button.textContent = "찾는 중";
    try {
        const { ocid } = JSON.parse(await callNexon(`id?${new URLSearchParams({ character_name: name })}`, signal));
        if (typeof ocid !== "string" || !ocid) throw unreadable();
        const label = await labelOf(ocid);
        if (!picker.find(label)) {
            const basic = JSON.parse(await callNexon(`character/basic?${new URLSearchParams({ ocid })}`, signal));
            signal.throwIfAborted();
            remove(ocid);
            saveAdded([...readAdded(), entryOf(ocid, basic)]);
            await fill(signal);
        }
        signal.throwIfAborted();
        open(label);
    } catch (failure) {
        if (signal.aborted) return;
        if (failure.isKeyRejected) handlers.onRejectedKey(failure.message);
        else error.textContent = messageOf(failure);
    } finally {
        button.ariaDisabled = null;
        button.textContent = "추가";
    }
}

function open(label) {
    form.elements[0].value = "";
    picker.unhide(label);
    handlers.onAdded(picker.find(label));
}

// 월드 줄은 위아래 화살표로도 옮겨 다니고 Enter 나 Space 로 연다.
document.getElementById("worlds").addEventListener("keydown", event => {
    const rows = [...event.currentTarget.querySelectorAll("li:not([hidden]) > .row")];
    const at = rows.indexOf(document.activeElement);
    const next = { ArrowUp: Math.max(at - 1, 0), ArrowDown: Math.min(at + 1, rows.length - 1), Home: 0, End: rows.length - 1 }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    rows[next].focus();
});

document.addEventListener("visibilitychange", () => {
    if (document.hidden) {
        leftAt = Date.now();
    } else if (hasKey() && Date.now() - leftAt >= AWAY) {
        // 빈 목록을 그리게 해 서버만 깨운다. 실패해도 할 일이 없다.
        render("characters", NO_ACCOUNT).catch(() => {});
    }
});

/** 키를 지웠을 때. 추가한 캐릭터는 키 지우기를 눌렀을 때만 app.js 가 지운다. */
export function forget() {
    closing.abort();
    closing = new AbortController();
    form?.remove();
    form = undefined;
    account = NO_ACCOUNT;
    unsaved = undefined;
}
