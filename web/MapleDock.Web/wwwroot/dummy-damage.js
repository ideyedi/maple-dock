// 허수딜 기록 화면. 적은 것을 읽고 셈하는 것은 서버(DummyResult.razor)가 한다. 서버에는 적은 것과 스탯만 보내고 누구의 것인지는 보내지 않는다.
import { addressOf, statOf as statInTab } from "./character.js";
import { arrange } from "./choices.js";
import { dummyOf, saveDummy, STORED } from "./dummies.js";
import { render } from "./fragments.js";
import { callNexon, koreanDay, messageOf } from "./nexon.js";
import * as picker from "./picker.js";
import { POTIONS, readPotions, savePotions, watchPicker } from "./scheduler.js";

/** 적는 동안 서버를 부르지 않는다. */
const PAUSE = 250;

const screen = document.getElementById("dummy-damage");
const part = name => screen.querySelector(`[data-part=${name}]`);
const [select, empty, result, gains, saveButton, overviewButton, removeButton, status] = ["character", "empty", "result", "gains", "save", "overview", "remove", "status"].map(part);
const form = screen.querySelector("form");
const inputs = [...form.querySelectorAll("[data-name]")];

/** 여기서 받은 스탯 { body, time }. 캐릭터는 이름표로 찾는다. 이 창에만 둔다. */
const stats = new Map();
/** 고른 캐릭터. */
let chosen;
/** 마지막으로 따라간, 보던 캐릭터의 이름표. */
let followed;
/** 칸을 채운 기록. 다른 창에서 바꿨는지 견준다. */
let filledWith;
let previewing, saving, timer, handlers;

/** onRejectedKey 는 넥슨이 키를 거절했을 때, onOpen 은 개요 보기를 눌렀을 때 그 캐릭터와 열 탭으로 부른다. */
export function open(given) {
    handlers = given;
    show();
    screen.querySelector("h2").focus({ preventScroll: true });
}

/** 캐릭터 목록, 보던 캐릭터, 저장한 기록, 켠 물약이 바뀌었을 수 있을 때. */
export function show() {
    const { shown, hidden } = arrange(picker.all(), { ...picker.choices, world: "" });
    const active = picker.activeCharacter() ?? hidden[0];
    const isMoved = active.label !== followed;
    followed = active.label;
    const next = (isMoved ? undefined : picker.find(chosen.label)) ?? active;
    select.replaceChildren(...[...shown, ...hidden].map(({ label, name, world, level }) => new Option(`${name} · ${world} Lv.${level}`, label)));
    select.value = next.label;
    const isSame = next.label === chosen?.label && filledWith === JSON.stringify(dummyOf(next.label));
    chosen = next;
    if (isSame) refresh();
    else fill();
}

/** 키를 지웠을 때. 받던 것도 끊는다. */
export function clear() {
    saving?.abort();
    saving = chosen = followed = undefined;
    stats.clear();
    select.replaceChildren();
    fill();
}

/** 이 창에서 받은 가장 새 스탯. */
export function statOf({ ocid, label }) {
    const [mine, other] = [stats.get(label), statInTab(ocid)];
    return mine && !(other?.time > mine.time) ? mine : other;
}

/** 고른 캐릭터의 기록을 칸에 채운다. 없으면 비운다. */
function fill() {
    const record = chosen && dummyOf(chosen.label);
    filledWith = JSON.stringify(record);
    for (const input of inputs) input.value = record?.[input.dataset.name] ?? "";
    status.textContent = record ? savedText(record) : "";
    showSaved(record);
    refresh();
}

function showSaved(record) {
    overviewButton.hidden = removeButton.hidden = !record;
}

/** 물약은 일정 탭이나 다른 창에서도 고른다. */
function refresh() {
    check(readPotions());
    preview(0);
}

const savedText = ({ date }) => `${Number(date.slice(5, 7))}월 ${Number(date.slice(8))}일에 측정한 기록이 저장되어 있습니다.`;

const written = () => Object.fromEntries(inputs.map(({ dataset, value }) => [dataset.name, value.trim()]));

/** 피해량과 시간이 그대로면 같은 측정이라, 다시 저장해도 측정한 날과 그때의 스탯은 그대로 둔다. */
function measured({ label }, { damage, time }) {
    const record = dummyOf(label);
    return record?.state && record.damage === damage && record.time === time ? record : undefined;
}

/** 서버가 읽고 셈한 결과. */
async function draw(character, entry, signal) {
    const state = measured(character, entry)?.state, stat = statOf(character);
    const parts = [JSON.stringify({ ...entry, potions: readPotions() }).slice(1, -1), ...(state ? [`"state":${JSON.stringify(state)}`] : stat ? [`"stat":${stat.body}`] : [])];
    return (await render("dummy-damage", `{${parts}}`, signal)).querySelector(".dummy-result");
}

function preview(pause = PAUSE) {
    clearTimeout(timer);
    previewing?.abort();
    const entry = written();
    empty.hidden = Boolean(chosen && (entry.damage || entry.time));
    if (!empty.hidden) {
        result.replaceChildren();
        gains.replaceChildren();
        return;
    }
    const { signal } = previewing = new AbortController();
    timer = setTimeout(async () => {
        try {
            const content = await draw(chosen, entry, signal);
            if (signal.aborted) return;
            gains.replaceChildren(...content.querySelectorAll("ul"));
            result.replaceChildren(content);
        } catch (error) {
            if (signal.aborted) return;
            gains.replaceChildren();
            result.textContent = messageOf(error);
        }
    }, pause);
}

/** 읽히는 것을 확인한 뒤에, 받아 둔 스탯이 없을 때만 한 건을 부른다. */
async function save() {
    if (saving) return;
    const { signal } = saving = new AbortController();
    const character = chosen, entry = written();
    saveButton.ariaDisabled = "true";
    status.textContent = "저장하는 중";
    try {
        let content = await draw(character, entry, signal);
        if (!("ready" in content.dataset)) {
            status.textContent = entry.damage && entry.time ? "적은 것을 확인해 주세요." : "총 피해량과 측정 시간을 적어 주세요.";
            return;
        }
        let lack = "";
        const kept = measured(character, entry);
        if (!kept && !statOf(character)) {
            try {
                stats.set(character.label, { body: await callNexon(addressOf("stat", character.ocid), signal), time: new Date() });
                content = await draw(character, entry, signal);
            } catch (error) {
                if (signal.aborted) return;
                if (error.isKeyRejected) {
                    handlers.onRejectedKey(error.message);
                    return;
                }
                lack = ` 전투력은 함께 저장하지 못했습니다. ${messageOf(error)}`;
            }
        }
        const { state } = content.dataset;
        const record = { ...entry, date: kept?.date ?? koreanDay(new Date()), state: state && JSON.parse(state) };
        const isSaved = saveDummy(character.label, record);
        // 그사이 다른 캐릭터를 골랐으면 그 화면을 둔다.
        if (character.label !== chosen.label) return;
        status.textContent = isSaved ? `저장했습니다.${lack}` : "브라우저가 저장을 막아 저장하지 못했습니다.";
        if (!isSaved) return;
        filledWith = JSON.stringify(record);
        showSaved(record);
        preview(0);
    } catch (error) {
        if (!signal.aborted) status.textContent = messageOf(error);
    } finally {
        if (saving?.signal === signal) saving = undefined;
        saveButton.ariaDisabled = null;
    }
}

/** 칸에 적힌 것은 남겨, 잘못 눌렀으면 다시 저장할 수 있다. */
function remove() {
    const isRemoved = saveDummy(chosen.label, undefined);
    status.textContent = isRemoved ? "기록을 지웠습니다." : "브라우저가 저장을 막아 지우지 못했습니다.";
    if (!isRemoved) return;
    filledWith = undefined;
    showSaved();
    saveButton.focus();
    preview(0);
}

const { check } = watchPicker(screen, readPotions, ids => {
    savePotions(ids);
    refresh();
});
select.addEventListener("change", () => {
    chosen = picker.find(select.value);
    fill();
});
form.addEventListener("input", event => {
    if (event.target === select) return;
    status.textContent = "";
    preview();
});
form.addEventListener("submit", event => {
    event.preventDefault();
    save();
});
overviewButton.addEventListener("click", () => handlers.onOpen(chosen, "overview"));
removeButton.addEventListener("click", remove);
// 다른 창에서 고치거나 지운 것과 켠 물약을 따라간다.
window.addEventListener("storage", ({ key }) => {
    if ([STORED, POTIONS].includes(key) && chosen && !screen.hidden) show();
});
