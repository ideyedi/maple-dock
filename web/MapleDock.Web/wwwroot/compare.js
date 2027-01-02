// 캐릭터 비교 화면. 셈은 서버(CompareResult.razor)가 한다. 받지 않았거나 오래된 것이 있으면 버튼에 몇 건인지 적고, 누를 때만 넥슨을 부른다.
import { addressOf, responseOf } from "./character.js";
import { arrange } from "./choices.js";
import { render } from "./fragments.js";
import { find, renew } from "./library.js";
import { keep } from "./looks.js";
import { fetchNexon, fetchedText, isNewer, isRecent, isUsable, messageOf, unreadable } from "./nexon.js";
import * as picker from "./picker.js";

/** 견주는 데 쓰는 응답. 부르는 차례다. */
const NAMES = ["basic", "stat", "item-equipment", "hexamatrix"];

const screen = document.getElementById("compare");
const form = screen.querySelector("form");
const selects = [...form.querySelectorAll("select")];
const button = form.querySelector(":scope > button");
/** 목록에 없는 상대의 닉네임을 넣는 칸. 첫 화면을 무겁게 하지 않게 여기서 만든다. 글은 Core 의 CharacterComparison 과 같다. */
const finder = document.createElement("fieldset");
finder.innerHTML = `
    <div class="key-row">
        <input class="field" placeholder="닉네임으로 상대 넣기" aria-label="닉네임으로 상대 넣기" autocomplete="off" autocapitalize="none" spellcheck="false" enterkeyhint="search">
        <button type="submit">찾기 · 호출 2건</button>
    </div>
    <p class="error" role="alert"></p>`;
form.querySelector(".compare-picks").after(finder);
const [status, result] = ["status", "result"].map(name => screen.querySelector(`[data-part=${name}]`));

/** 여기서 받은 응답. 이름마다 { body, time } 이고 캐릭터는 이름표로 찾는다. 이 창에만 둔다. */
const received = new Map();
/** 새로 받은 응답마다 그전에 쓰던 것. 서버가 풀지 못하면 되돌린다. */
const replaced = new WeakMap();
/** 고른 둘의 이름표. */
let chosen = [];
/** 마지막으로 보인 목록의 이름표와, 그 뒤에 닉네임으로 추가하고 아직 보고 오지 않은 캐릭터. 처음 보고 돌아오면 왼쪽을 밀어내지 않고 오른쪽에 둔다. */
let listed = new Set(), added = [];
/** 그렇게 오른쪽에 둔 캐릭터. 그것을 보고 있는 동안에는 왼쪽으로 옮기지 않는다. */
let placed;
/** 그려 둔 결과를 만든 둘과 응답 { names, used }, 그리는 중인 것. */
let drawn, drawing, working, handlers;
/** 받아 보았지만 다 받지는 못한 둘. 받은 것만으로 견준다. */
let tried;
/** 받아 두고도 우리 서버가 그리지 못한 둘. */
let undrawn;
/** 버튼에 센 것 { label, name, response }. response 는 가진 것이고, 누르면 이것만 부른다. */
let due = [];

/** onRejectedKey 는 넥슨이 키를 거절했을 때 부른다. */
export function open(given) {
    handlers = given;
    // 보던 캐릭터가 왼쪽이다. 오른쪽은 앞서 고른 것을 둔다.
    const active = picker.activeCharacter()?.label;
    watchList();
    if (active !== placed) placed = undefined;
    if (added.includes(active) && active !== chosen[0] && picker.find(chosen[0])) {
        chosen = [chosen[0], active];
        placed = active;
        added = added.filter(label => label !== active);
    } else if (active && active !== placed && active !== chosen[0]) chosen = [active, chosen[1] === active ? chosen[0] : chosen[1]];
    show();
    screen.querySelector("h2").focus({ preventScroll: true });
}

function watchList() {
    const characters = picker.all();
    if (listed.size > 0) added.push(...characters.filter(({ isAdded, label, aliases }) => isAdded && ![label, ...aliases].some(name => listed.has(name))).map(({ label }) => label));
    listed = new Set(characters.map(({ label }) => label));
}

/** 캐릭터 목록이나 받아 둔 것이 바뀌었을 수 있을 때. */
export function show() {
    watchList();
    const { shown, hidden } = arrange(picker.all(), { ...picker.choices, world: "" });
    const characters = [...shown, ...hidden];
    const left = picker.find(chosen[0]) ?? characters[0];
    const right = picker.find(chosen[1]) ?? characters.find(character => character !== left);
    chosen = [left?.label, right?.label];
    for (const [index, select] of selects.entries()) {
        select.replaceChildren(...characters.map(({ label, name, world, level }) => new Option(`${name} · ${world} Lv.${level}`, label)));
        select.value = chosen[index] ?? "";
    }
    refresh();
}

/** 키를 지웠을 때. 받던 것도 끊는다. */
export function clear() {
    working?.abort();
    drawing?.abort();
    received.clear();
    chosen = [];
    listed.clear();
    added = [];
    drawn = tried = undrawn = placed = undefined;
    due = [];
    result.replaceChildren();
    status.textContent = "";
    for (const select of selects) select.replaceChildren();
    finder.elements[0].value = finder.querySelector(".error").textContent = "";
}

/** 닉네임으로 찾은 캐릭터를 오른쪽에 둔다. 왼쪽이 비었으면 왼쪽이다. 찾으면서 받은 기본 정보는 견줄 때 다시 부르지 않는다. 그사이 다른 화면으로 갔으면 돌아왔을 때 보인다. */
function pickFound(character, basic) {
    if (basic) {
        keep(character, basic);
        received.set(character.label, { ...receivedOf(character), basic });
    }
    chosen[picker.find(chosen[0]) ? 1 : 0] = character.label;
    if (!screen.hidden) show();
}

/** 이 화면에서 받은 것. 캐릭터를 열 때 다시 부르지 않게 넘긴다. */
export const receivedOf = ({ label, aliases = [] }) => received.get([label, ...aliases].find(name => received.has(name))) ?? {};

/** 이 창에서 받은 가장 새 응답. */
function responsesOf(character) {
    const mine = receivedOf(character);
    return Object.fromEntries(NAMES.map(name => {
        const other = responseOf(name, character.ocid);
        return [name, mine[name] && !isNewer(other, mine[name]) ? mine[name] : other];
    }).filter(([, response]) => response));
}

const pair = () => chosen.map(label => picker.find(label));
const nameOfPair = () => chosen.join();
const lacks = character => NAMES.some(name => !(name in responsesOf(character)));
/** 둘을 견줄 수 없는 까닭. */
const reasonOf = characters => characters.some(character => !character) ? status.dataset.needsTwo : characters[0] === characters[1] ? status.dataset.same : "";
/** 다 받았거나, 받아 보았지만 빠진 것이 있어 받은 것만으로 견준다. */
const isReady = characters => !reasonOf(characters) && (!characters.some(lacks) || tried === nameOfPair() && characters.every(character => "basic" in responsesOf(character)));

/** 견줄 수 있으면 결과를 보이고, 버튼을 맞춘다. */
function refresh() {
    const characters = pair(), reason = reasonOf(characters);
    if (reason || !working) status.textContent = reason;
    if (tried !== nameOfPair()) tried = undefined;
    if (undrawn !== nameOfPair()) undrawn = undefined;
    if (isReady(characters)) draw(characters);
    else {
        drawing?.abort();
        drawn = undefined;
        result.replaceChildren();
    }
    showButton();
}

/** 빠진 것이 있으면 그것이 먼저다. 그다음이 그리지 못한 것이고, 둘 다 아니면 오래된 것을 새로 받는다. 할 일이 없으면 숨긴다. */
function showButton() {
    const characters = pair(), isComparing = isReady(characters), isLacking = !reasonOf(characters) && characters.some(lacks), isRetry = Boolean(undrawn) && !isLacking;
    due = isRetry || reasonOf(characters) ? [] : characters.flatMap(character => {
        const responses = responsesOf(character);
        return NAMES.filter(name => !(name in responses) || isComparing && !isRecent(responses[name].time)).map(name => ({ label: character.label, name, response: responses[name] }));
    });
    // 키를 넣거나 지우기 전에 추가한 캐릭터는 찾는 데 한 건이 더 든다.
    const calls = due.length + characters.filter(character => character && !isUsable(character.ocid) && due.some(({ label }) => label === character.label)).length;
    const hadFocus = document.activeElement === button;
    button.hidden = calls === 0 && !isRetry;
    button.textContent = working ? "불러오는 중" : isRetry ? "다시 시도" : `${isLacking ? "비교하기" : "새로고침"} · 호출 ${calls}건`;
    button.ariaDisabled = working ? "true" : null;
    button.classList.toggle("primary", isLacking || isRetry);
    // 다 받으면 누른 버튼이 사라진다.
    if (hadFocus && button.hidden) selects[1].focus();
}

/** 그린 뒤로 달라진 것이 없으면 두어 보던 자리를 지킨다. 다른 둘을 그리던 중이었으면 그만둔다. */
async function draw(characters) {
    const responses = characters.map(responsesOf), used = responses.flatMap(Object.values), names = nameOfPair();
    drawing?.abort();
    if (drawn?.used.length === used.length && used.every((response, index) => response === drawn.used[index])) {
        undrawn = undefined;
        return;
    }
    const { signal } = drawing = new AbortController();
    const [left, right] = responses.map(given => `{${Object.entries(given).map(([name, { body }]) => `"${name}":${body}`)}}`);
    try {
        const content = await render("compare", `{"left":${left},"right":${right}}`, signal);
        if (signal.aborted) return;
        if (revert(characters, responses, content.querySelector(".compare-result").dataset.unreadable)) {
            tried = names;
            refresh();
            status.textContent = `다 받지 못했습니다. ${messageOf(unreadable())}`;
            return;
        }
        // 견준 값 가운데 가장 오래된 것의 시각이다.
        const times = responses.map(given => new Date(Math.min(...Object.values(given).map(({ time }) => time))));
        for (const [index, name] of [...content.querySelector("thead").querySelectorAll("th")].entries()) {
            const fetched = document.createElement("span");
            fetched.className = "fetched muted";
            fetched.textContent = fetchedText(times[index]);
            name.append(fetched);
        }
        content.querySelector("[data-part=other-days]").hidden = times[0].toDateString() === times[1].toDateString();
        result.replaceChildren(content);
        drawn = { names, used };
        undrawn = undefined;
        for (const response of used) replaced.delete(response);
    } catch (error) {
        if (signal.aborted) return;
        undrawn = names;
        // 새로 받은 것을 그리지 못했으면 보던 것을 둔다.
        if (drawn?.names !== names) {
            drawn = undefined;
            result.replaceChildren();
        }
        status.textContent = messageOf(error);
    }
    showButton();
}

/** 서버가 풀지 못한 것("0.stat" 은 왼쪽의 스탯) 가운데 여기서 받은 것을 버리고 앞서 쓰던 것으로 되돌린다. 버린 것이 있으면 참이다. */
function revert(characters, responses, broken) {
    const thrown = (broken?.split(" ") ?? []).map(place => place.split(".")).filter(([at, name]) => receivedOf(characters[at])[name] === responses[at][name]);
    for (const [at, name] of thrown) {
        const { [name]: response, ...others } = receivedOf(characters[at]), before = replaced.get(response);
        received.set(characters[at].label, before ? { ...others, [name]: before } : others);
    }
    return thrown.length > 0;
}

/** 받은 기본 정보로 목록의 이름과 레벨을 맞춘다. 맞지 않으면 캐릭터를 열 때 옛것으로 보고 또 부른다. */
function matchList(character, { body }) {
    const basic = JSON.parse(body);
    if (typeof basic.character_name === "string" && Number.isInteger(basic.character_level)) picker.setBasic(character, basic);
}

/** 버튼에 센 것만 차례로 부른다. 그 자료나 그 캐릭터에만 생긴 일이면 나머지는 마저 받고, 받지 못한 것은 먼저 있던 값을 둔다. 부를 것이 없으면 다시 그리기만 한다. */
async function receive() {
    if (working || button.hidden) return;
    if (due.length === 0) {
        refresh();
        return;
    }
    const wanted = due;
    const { signal } = working = new AbortController();
    refresh();
    let reason = "";
    const asked = nameOfPair();
    const attempt = async call => {
        try {
            await call();
        } catch (error) {
            if (signal.aborted || !(error.isLimited || error.isUnknownId)) throw error;
            reason ||= messageOf(error);
        }
    };
    try {
        for (const given of pair().filter(({ label }) => wanted.some(item => item.label === label))) await attempt(async () => {
            // 키를 넣거나 지우기 전에 추가한 캐릭터면 닉네임으로 다시 찾는다.
            if (!isUsable(given.ocid)) await renew(given);
            const character = picker.find(given.label);
            for (const { name, response: before } of wanted.filter(({ label }) => label === given.label)) await attempt(async () => {
                // 그사이 다른 화면에서 받았다.
                if (responsesOf(character)[name] !== before) return;
                const response = await fetchNexon(addressOf(name, character.ocid), signal);
                if (before) replaced.set(response, before);
                // 레벨이 오르면 캐릭터 화면이 받아 둔 것을 버린다. 견주던 것은 여기에 남긴다.
                received.set(character.label, { ...responsesOf(character), [name]: response });
                if (name === "basic") matchList(character, response);
            });
        });
    } catch (error) {
        if (signal.aborted) return;
        if (error.isKeyRejected) {
            handlers.onRejectedKey(error.message);
            return;
        }
        reason = messageOf(error);
    } finally {
        if (working?.signal === signal) working = undefined;
    }
    // 받는 동안 다른 캐릭터를 골랐으면 까닭은 그 둘의 것이 아니다.
    const isSame = asked === nameOfPair();
    if (isSame && reason) tried = asked;
    show();
    if (isSame && reason) status.textContent = `다 받지 못했습니다. ${reason}`;
}

/** 켜 둔 채 받은 지 15분이 지나면 새로 받을 수 있다. 넥슨도 우리 서버도 부르지 않는다. */
function recount() {
    if (!working && !screen.hidden && !document.hidden) showButton();
}
window.addEventListener("focus", recount);
document.addEventListener("visibilitychange", recount);
setInterval(recount, 60_000);

for (const [index, select] of selects.entries()) select.addEventListener("change", () => {
    chosen[index] = select.value;
    refresh();
});
form.addEventListener("submit", event => {
    event.preventDefault();
    // 닉네임 칸에서 Enter 를 누르면 첫 버튼인 찾기가 눌린 것으로 온다.
    if (event.submitter === finder.elements[1]) find(finder, pickFound);
    else receive();
});
