// 허수딜 기록 화면. 적은 것을 읽고 셈하는 것은 서버(DummyResult.razor)가 한다. 서버에는 적은 것과 스탯, 장비만 보내고 누구의 것인지는 보내지 않는다.
import { addressOf, responseOf } from "./character.js";
import { arrange } from "./choices.js";
import { beforeOf, dummyOf, saveDummy, STORED } from "./dummies.js";
import { render } from "./fragments.js";
import { renew } from "./library.js";
import { fetchNexon, isNewer, isRecent, isUsable, koreanDay, messageOf } from "./nexon.js";
import * as picker from "./picker.js";
import { POTIONS, readPotions, savePotions, watchPicker } from "./scheduler.js";

/** 적는 동안 서버를 부르지 않는다. */
const PAUSE = 250;
/** 도핑을 셈하는 데 쓰는 응답. 부르는 차례다. */
const [STAT, GEAR] = ["stat", "item-equipment"];

const screen = document.getElementById("dummy-damage");
const part = name => screen.querySelector(`[data-part=${name}]`);
const [select, empty, result, saveButton, overviewButton, removeButton, status, total, lack, slot] = ["character", "empty", "result", "save", "overview", "remove", "status", "total", "lack", "picker"].map(part);
const form = screen.querySelector("form");
const inputs = [...form.querySelectorAll("[data-name]")];
const summary = screen.querySelector("#dummy-potions summary");

/** 여기서 받은 응답. 이름마다 { body, time } 이고 캐릭터는 이름표로 찾는다. 이 창에만 둔다. */
const received = new Map();
/** 마지막으로 보낸 { base, stat, gear } 와 서버가 그것을 풀어 준 스탯(state). 장비의 응답은 커서, 같은 것이면 state 만 보낸다. */
let solved;
/** 물약을 고르는 칸을 받은 뒤의 watchPicker. */
let potions;
/** 고른 캐릭터. */
let chosen;
/** 마지막으로 따라간, 보던 캐릭터의 이름표. */
let followed;
/** 칸을 채운 기록. 다른 창에서 바꿨는지 견준다. */
let filledWith;
/** 마지막으로 지운 기록 { label, record, before }. before 는 바로 앞의 것이다. */
let removed;
/** 받지 못한 까닭을 붙인 상태 줄(text)과, 받지 못한 것의 이름(name), 나중에 받으면 그 대신 남길 글(kept). */
let lacked;
/** 받기를 눌렀다가 받지 못한 것의 이름. */
let failedName;
let previewing, working, timer, handlers;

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
    const isMoved = active !== picker.find(followed);
    followed = active.label;
    const next = (isMoved ? undefined : picker.find(chosen.label)) ?? active;
    select.replaceChildren(...[...shown, ...hidden].map(({ label, name, world, level }) => new Option(`${name} · ${world} Lv.${level}`, label)));
    select.value = next.label;
    const isSame = next === picker.find(chosen?.label) && filledWith === JSON.stringify(dummyOf(next.label));
    chosen = next;
    if (isSame) refresh();
    else fill();
}

/** 키를 지웠을 때. 받던 것도 끊는다. */
export function clear() {
    working?.abort();
    working = chosen = followed = solved = potions = removed = undefined;
    received.clear();
    for (const holder of [select, slot, total]) holder.replaceChildren();
    fill();
}

/** 이 창에서 받은 가장 새 스탯과 장비. 받지 않은 것은 값이 없다. */
export function receivedOf({ ocid, label }) {
    return Object.fromEntries([STAT, GEAR].map(name => {
        const [mine, other] = [received.get(label)?.[name], responseOf(name, ocid)];
        return [name, mine && !isNewer(other, mine) ? mine : other];
    }));
}

/** 고른 캐릭터의 기록을 칸에 채운다. 없으면 비운다. */
function fill() {
    const record = chosen && dummyOf(chosen.label);
    filledWith = JSON.stringify(record);
    for (const input of inputs) input.value = record?.[input.dataset.name] ?? "";
    status.textContent = record ? savedText(record) : "";
    lack.textContent = "";
    showSaved(record);
    refresh();
}

function showSaved(record) {
    overviewButton.hidden = removeButton.hidden = !record;
}

/** 물약은 일정 탭이나 다른 창에서도 고른다. */
function refresh() {
    potions?.check();
    preview(0);
}

/** 올해가 아니면 해도 적는다. 데스크톱의 DummyDamageModel.DayText 와 같다. */
const dayText = date => `${date.slice(0, 4) === koreanDay(new Date()).slice(0, 4) ? "" : `${date.slice(0, 4)}년 `}${Number(date.slice(5, 7))}월 ${Number(date.slice(8))}일`;
const savedText = ({ date }) => `${dayText(date)}에 측정한 기록이 저장되어 있습니다.`;

const written = () => Object.fromEntries(inputs.map(({ dataset, value }) => [dataset.name, value.trim()]));

/** 피해량과 시간이 그대로면 같은 측정이라, 다시 저장해도 측정한 날과 그때의 스탯은 그대로 둔다. 방금 지운 것도 같다. */
function measured({ label }, { damage, time }) {
    const record = dummyOf(label) ?? (removed?.label === label ? removed.record : undefined);
    return record?.state && record.damage === damage && record.time === time ? record : undefined;
}

const isSameEntry = (record, { damage, time }) => record?.damage === damage && record?.time === time;

/** entry 를 저장하면 그 앞의 것. 같은 측정이면 그대로 두고, 같은 날 다시 저장한 것은 고쳐 적은 것으로 본다. 데스크톱의 SavedDummy.PreviousFor 와 같다. */
function previousFor({ label }, entry) {
    const record = dummyOf(label);
    if (!record) return removed?.label === label && isSameEntry(removed.record, entry) ? removed.before : undefined;
    return isSameEntry(record, entry) || record.date === koreanDay(new Date()) ? beforeOf(label) : record;
}

/** 저장한 그대로일 때 결과에서 견줄 앞의 기록. 잰 때의 전투력이 없으면 지금 것과 견주지 않게 뺀다. */
function comparedWith({ label }, entry) {
    const record = dummyOf(label), before = isSameEntry(record, entry) ? beforeOf(label) : undefined;
    return before && !record.state ? { ...before, state: undefined } : before;
}

/** 공격력%까지 풀려 있어 응답을 다시 보내지 않아도 되는 스탯. */
const isWhole = state => Boolean(state?.damage?.attackPercent);

/** 서버가 읽고 셈한 결과와 고르는 칸, 더 받을 것의 이름. isNew 면 새로 잰 값을 저장하는 것이라, 받은 지 오래된(isRecent) 스탯과 장비는 없는 것으로 친다. 그대로 쓰면 그사이 장비를 올렸을 때 옛 전투력이 잰 때의 것으로 남는다. */
async function draw(character, entry, signal, isNew = false) {
    const base = measured(character, entry)?.state, responses = receivedOf(character);
    const [stat, gear] = [STAT, GEAR].map(name => isNew && !isRecent(responses[name]?.time) ? undefined : responses[name]);
    const isSame = solved && solved.stat === stat && solved.gear === gear && JSON.stringify(solved.base) === JSON.stringify(base);
    const state = isSame ? solved.state : base, needsResponses = !isWhole(state);
    const parts = [JSON.stringify({ ...entry, potions: readPotions(), state, before: comparedWith(character, entry) }).slice(1, -1)];
    // 장비는 스탯이 있어야 풀린다.
    if (stat && needsResponses) parts.push(`"${STAT}":${stat.body}`, ...gear ? [`"${GEAR}":${gear.body}`] : []);
    const content = await render("dummy-damage", `{${parts}}`, signal);
    const [answer, picker] = [".dummy-result", ".potions"].map(selector => content.querySelector(selector));
    const given = answer.dataset.state && JSON.parse(answer.dataset.state);
    if (needsResponses && isWhole(given)) solved = { base, stat, gear, state: given };
    // 이 버튼은 스탯이나 공격력%가 없을 때만 온다.
    const button = picker.querySelector("[data-act=receive]"), lacking = button ? [...stat ? [] : [STAT], ...gear ? [] : [GEAR]] : [];
    if (lacking.length > 0) {
        button.textContent = `${stat ? "장비" : "스탯"} 받기 · 호출 ${lacking.length}건`;
        button.hidden = false;
    }
    return { answer, picker, state: given, isReady: "ready" in answer.dataset, lacking };
}

function preview(pause = PAUSE) {
    clearTimeout(timer);
    previewing?.abort();
    const entry = written(), isBlank = !entry.damage && !entry.time;
    empty.hidden = Boolean(chosen && !isBlank);
    if (isBlank || !chosen) result.replaceChildren();
    if (!chosen) return;
    // 여기나 다른 화면에서 받았으면 까닭은 지난 일이다.
    const responses = receivedOf(chosen);
    if (status.textContent === lacked?.text && responses[lacked.name]) status.textContent = lacked.kept;
    if (responses[failedName]) lack.textContent = "";
    const { signal } = previewing = new AbortController();
    timer = setTimeout(async () => {
        try {
            const { answer, picker } = await draw(chosen, entry, signal);
            if (signal.aborted) return;
            showPicker(picker);
            // 접는 줄의 합계는 바뀌어도 읽히지 않아, 결과가 없으면 여기에 숨겨 적는다.
            result.classList.toggle("visually-hidden", isBlank);
            result.replaceChildren(isBlank ? total.textContent && `켠 물약 합계 ${total.textContent}` : answer);
        } catch (error) {
            if (signal.aborted) return;
            clearNumbers();
            result.classList.remove("visually-hidden");
            result.textContent = messageOf(error);
        }
    }, pause);
}

/** 고르는 칸은 처음 한 번만 넣는다. 그 뒤에는 초점과 그림이 남게 달라진 글만 옮긴다. */
function showPicker(fresh) {
    const button = "[data-act=receive]:not([hidden])", wasOnButton = document.activeElement.matches(button);
    total.textContent = fresh.dataset.total ?? "";
    if (potions) {
        const parts = fresh.querySelectorAll("[data-live]");
        for (const [index, part] of slot.querySelectorAll("[data-live]").entries()) {
            if (part.innerHTML !== parts[index].innerHTML) part.replaceChildren(...parts[index].childNodes);
        }
        // 받고 나면 누른 버튼이 사라지거나 글이 바뀐다.
        if (wasOnButton) (slot.querySelector(button) ?? summary).focus();
    } else {
        slot.replaceChildren(fresh);
        potions = watchPicker(fresh, readPotions, ids => {
            savePotions(ids);
            refresh();
        });
        potions.check();
    }
    showWorking();
}

/** 셈하지 못했으면 앞의 숫자를 지운다. 두면 다른 캐릭터나 앞서 켠 물약의 것이 지금 것으로 읽힌다. */
function clearNumbers() {
    if (document.activeElement.matches("[data-act=receive]")) summary.focus();
    total.textContent = "";
    for (const part of slot.querySelectorAll("[data-live]")) part.textContent = part.dataset.live;
}

/** disabled 로 끄면 키보드로 누른 자리를 잃는다. */
function showWorking() {
    for (const button of [saveButton, slot.querySelector("[data-act=receive]")]) {
        if (button) button.ariaDisabled = working ? "true" : null;
    }
}

/** 저장하기와 스탯 받기는 한 번에 하나만 한다. 오류는 누른 버튼 가까이(notice)에 적는다. */
async function work(notice, run) {
    if (working) return;
    const { signal } = working = new AbortController();
    showWorking();
    try {
        await run(await usable(chosen, signal), signal);
    } catch (error) {
        if (signal.aborted) return;
        if (error.isKeyRejected) handlers.onRejectedKey(error.message);
        else notice.textContent = messageOf(error);
    } finally {
        if (working?.signal === signal) working = undefined;
        showWorking();
    }
}

/** 키를 넣거나 지우기 전에 추가한 캐릭터면 닉네임으로 다시 찾는다. 찾지 못해도 적은 것은 저장하게 둔다. */
async function usable(character, signal) {
    if (isUsable(character.ocid)) return character;
    try {
        await renew(character);
    } catch (error) {
        if (signal.aborted || error.isKeyRejected) throw error;
        return character;
    }
    show();
    return picker.find(character.label);
}

/** 없는 것만 부른다. 스탯을 받지 못하면 장비는 부르지 않는다. 받지 못한 것이 있으면 그 이름과 까닭을 돌려준다. */
async function receive({ ocid, label }, names, signal) {
    for (const name of names) {
        try {
            const response = await fetchNexon(addressOf(name, ocid), signal);
            received.set(label, { ...received.get(label), [name]: response });
        } catch (error) {
            if (signal.aborted || error.isKeyRejected) throw error;
            return { name, reason: messageOf(error) };
        }
    }
}

/** 저장하지 않고 칸마다의 숫자만 본다. */
const receiveStats = () => work(lack, async (character, signal) => {
    lack.textContent = "";
    failedName = undefined;
    const { lacking } = await draw(character, written(), signal);
    const failure = await receive(character, lacking, signal);
    // 그사이 다른 캐릭터를 골랐으면 그 화면을 둔다.
    if (character.label !== chosen.label) return;
    failedName = failure?.name;
    if (failure) lack.textContent = `${failedName === STAT ? "스탯을" : "장비를"} 받지 못했습니다. ${failure.reason}`;
    preview(0);
});

/** 읽히는 것을 확인한 뒤에, 스탯과 장비 가운데 없는 것만 부른다. 새로 잰 값이면 오래된 것도 다시 부른다. 받지 못해도 저장한다. */
const save = () => work(status, async (character, signal) => {
    const entry = written(), kept = measured(character, entry);
    status.textContent = "저장하는 중";
    let content = await draw(character, entry, signal, !kept);
    if (!content.isReady) {
        status.textContent = entry.damage && entry.time ? "적은 것을 확인해 주세요." : "총 피해량과 측정 시간을 적어 주세요.";
        return;
    }
    const failure = await receive(character, content.lacking, signal);
    if (content.lacking.length > 0) content = await draw(character, entry, signal, !kept);
    const record = { ...entry, date: kept?.date ?? koreanDay(new Date()), state: content.state };
    const isSaved = saveDummy(character.label, record, previousFor(character, entry));
    if (isSaved) removed = undefined;
    // 그사이 다른 캐릭터를 골랐으면 그 화면을 둔다.
    if (character.label !== chosen.label) return;
    // 화면은 오래된 장비라도 있으면 그 공격력%로 셈한다.
    const lost = !content.state ? "전투력은 함께 저장하지 못했습니다." : receivedOf(character)[GEAR] ? "장비를 새로 받지 못해 전에 받은 공격력%로 계산했습니다." : "장비의 공격력%는 받지 못해 가정한 값으로 계산했습니다.";
    const note = failure ? ` ${lost} ${failure.reason}` : "";
    const isEdited = JSON.stringify(written()) !== JSON.stringify(entry);
    status.textContent = !isSaved ? "브라우저가 저장을 막아 저장하지 못했습니다." : isEdited ? "저장하는 동안 고친 값은 저장하지 않았습니다. 다시 저장해 주세요." : `저장했습니다.${note}`;
    // 전에 받은 것이 있으면 새로 받지 못한 것이라, 다시 열어도 까닭이 그대로다.
    lacked = isSaved && failure && !isEdited && !receivedOf(character)[failure.name] ? { text: status.textContent, name: failure.name, kept: `저장했습니다.${content.state ? "" : ` ${lost}`}` } : undefined;
    if (isSaved) {
        filledWith = JSON.stringify(record);
        showSaved(record);
    }
    preview(0);
});

/** 칸에 적힌 것과 지운 기록을 남겨, 잘못 눌렀으면 다시 저장할 수 있다. */
function remove() {
    const record = dummyOf(chosen.label), before = beforeOf(chosen.label);
    const isRemoved = saveDummy(chosen.label, undefined);
    status.textContent = isRemoved ? "기록을 지웠습니다." : "브라우저가 저장을 막아 지우지 못했습니다.";
    if (!isRemoved) return;
    removed = { label: chosen.label, record, before };
    filledWith = undefined;
    showSaved();
    saveButton.focus();
    preview(0);
}

slot.addEventListener("click", event => {
    if (event.target.closest("[data-act=receive]")) receiveStats();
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
