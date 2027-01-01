// 캐릭터 비교 화면. 셈은 서버(CompareResult.razor)가 한다. 받지 않은 것이 있으면 버튼에 몇 건인지 적고, 누를 때만 넥슨을 부른다.
import { addressOf, responseOf } from "./character.js";
import { arrange } from "./choices.js";
import { render } from "./fragments.js";
import { renew } from "./library.js";
import { fetchNexon, fetchedText, isNewer, isUsable, messageOf } from "./nexon.js";
import * as picker from "./picker.js";

/** 견주는 데 쓰는 응답. 부르는 차례다. */
const NAMES = ["basic", "stat", "item-equipment", "hexamatrix"];

const screen = document.getElementById("compare");
const form = screen.querySelector("form");
const selects = [...form.querySelectorAll("select")];
const button = form.querySelector("button");
const [status, result] = ["status", "result"].map(name => screen.querySelector(`[data-part=${name}]`));

/** 여기서 받은 응답. 이름마다 { body, time } 이고 캐릭터는 이름표로 찾는다. 이 창에만 둔다. */
const received = new Map();
/** 고른 둘의 이름표. */
let chosen = [];
/** 그려 둔 결과를 만든 것과, 그리는 중인 것. */
let drawn, drawing, working, handlers;
/** 받아 보았지만 다 받지는 못한 둘. 받은 것만으로 견준다. */
let tried;

/** onRejectedKey 는 넥슨이 키를 거절했을 때 부른다. */
export function open(given) {
    handlers = given;
    // 보던 캐릭터가 왼쪽이다. 오른쪽은 앞서 고른 것을 둔다.
    const active = picker.activeCharacter()?.label;
    if (active && active !== chosen[0]) chosen = [active, chosen[1] === active ? chosen[0] : chosen[1]];
    show();
    screen.querySelector("h2").focus({ preventScroll: true });
}

/** 캐릭터 목록이나 받아 둔 것이 바뀌었을 수 있을 때. */
export function show() {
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
    drawn = tried = undefined;
    result.replaceChildren();
    status.textContent = "";
    for (const select of selects) select.replaceChildren();
}

/** 이 화면에서 받은 것. 캐릭터를 열 때 다시 부르지 않게 넘긴다. */
export const receivedOf = ({ label }) => received.get(label) ?? {};

/** 이 창에서 받은 가장 새 응답. */
function responsesOf({ ocid, label }) {
    const mine = receivedOf({ label });
    return Object.fromEntries(NAMES.map(name => {
        const other = responseOf(name, ocid);
        return [name, mine[name] && !isNewer(other, mine[name]) ? mine[name] : other];
    }).filter(([, response]) => response));
}

const pair = () => chosen.map(label => picker.find(label));
const nameOfPair = () => chosen.join();
const lackingOf = character => NAMES.filter(name => !(name in responsesOf(character)));

/** 받을 것이 있으면 버튼을, 없으면 결과를 보인다. */
function refresh() {
    const characters = pair();
    const reason = characters.some(character => !character) ? status.dataset.needsTwo : characters[0] === characters[1] ? status.dataset.same : "";
    const calls = reason ? 0 : characters.flatMap(lackingOf).length;
    button.hidden = calls === 0;
    button.textContent = working ? "불러오는 중" : `비교하기 · 호출 ${calls}건`;
    button.ariaDisabled = working ? "true" : null;
    if (reason || !working) status.textContent = reason;
    if (tried !== nameOfPair()) tried = undefined;
    const isReady = calls === 0 || (tried !== undefined && characters.every(character => "basic" in responsesOf(character)));
    if (reason || !isReady) {
        drawing?.abort();
        drawn = undefined;
        result.replaceChildren();
    } else draw(characters);
}

/** 그린 뒤로 달라진 것이 없으면 두어 보던 자리를 지킨다. */
async function draw(characters) {
    const responses = characters.map(responsesOf), used = responses.flatMap(Object.values);
    if (drawn?.length === used.length && used.every((response, index) => response === drawn[index])) return;
    drawing?.abort();
    const { signal } = drawing = new AbortController();
    const [left, right] = responses.map(given => `{${Object.entries(given).map(([name, { body }]) => `"${name}":${body}`)}}`);
    try {
        const content = await render("compare", `{"left":${left},"right":${right}}`, signal);
        if (signal.aborted) return;
        // 견준 값 가운데 가장 오래된 것의 시각이다.
        for (const [index, name] of [...content.querySelector("thead").querySelectorAll("th")].entries()) {
            const fetched = document.createElement("span");
            fetched.className = "fetched muted";
            fetched.textContent = fetchedText(new Date(Math.min(...Object.values(responses[index]).map(({ time }) => time))));
            name.append(fetched);
        }
        result.replaceChildren(content);
        drawn = used;
    } catch (error) {
        if (signal.aborted) return;
        drawn = undefined;
        result.replaceChildren();
        status.textContent = messageOf(error);
    }
}

/** 없는 것만 차례로 부른다. 그 자료나 그 캐릭터에만 생긴 일이면 나머지는 마저 받고, 받은 것만으로 견준다. */
async function receive() {
    if (working || button.hidden) return;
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
        for (const given of pair()) await attempt(async () => {
            // 키를 넣거나 지우기 전에 추가한 캐릭터면 닉네임으로 다시 찾는다.
            if (!isUsable(given.ocid)) await renew(given);
            const character = picker.find(given.label);
            for (const name of lackingOf(character)) await attempt(async () => {
                const response = await fetchNexon(addressOf(name, character.ocid), signal);
                received.set(character.label, { ...received.get(character.label), [name]: response });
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
    // 다 받으면 누른 버튼이 사라진다.
    if (button.hidden && document.activeElement === document.body) selects[1].focus();
}

for (const [index, select] of selects.entries()) select.addEventListener("change", () => {
    chosen[index] = select.value;
    refresh();
});
form.addEventListener("submit", event => {
    event.preventDefault();
    receive();
});
