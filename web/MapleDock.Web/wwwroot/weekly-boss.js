// 주간 보스 화면. 고른 캐릭터마다 일정을 받아 이번 주에 남은 보스를 한 줄씩 보인다. 받는 규칙은 WeeklyBossModel.cs 와 같다.
// 줄의 글은 서버가 Core 로 적는다. 서버에는 일정만 보내고 이름은 여기서 채운다.
import { addressOf, isReceivingSchedule, scheduleOf as scheduleInTab } from "./character.js";
import { arrange, saveChoices } from "./choices.js";
import { tilesOf } from "./crystals.js";
import { render } from "./fragments.js";
import { callNexon, isNewer, isRecent, koreanDay, messageOf, receiveEach } from "./nexon.js";
import * as picker from "./picker.js";
import { isSameBossWeek, isToday } from "./scheduler.js";

/** 한 번에 부르는 캐릭터. 모두 한꺼번에 부르면 그동안 연 스킬이 끝까지 기다린다. */
const CALLS = 3;
/** 한 번에 그리는 캐릭터. 서버는 본문 1MiB, 묶음 5,000개까지 받는다. */
const DRAWN = 10;

const element = id => document.getElementById(id);
const screen = element("weekly-boss");
const part = name => screen.querySelector(`[data-part=${name}]`);
const sample = name => screen.querySelector(`[data-sample=${name}]`).content.firstElementChild.cloneNode(true);
const texts = screen.dataset;
const notice = element("weekly-boss-notice");
const picking = element("weekly-boss-picking");
const [fetchButton, stopButton, toggle, worldList, choiceList, list] = ["fetch", "stop", "toggle", "worlds", "choices", "rows"].map(part);
const progress = screen.querySelector("progress");
const crystals = part("crystals");
/** 숫자 칸의 [값, 설명]을 적는 자리. 설명은 처음에 적혀 온 것이 바탕이다. */
const tiles = [...crystals.querySelectorAll(".total-value")].map(value => [value, value.nextElementSibling]);
const [cleared, meso, left] = tiles.map(([, note]) => note.textContent);
const notes = { cleared, meso, left, noWeekly: texts.noWeekly, missing: texts.missing };

/** 여기서 받은 일정 { body, time }. 캐릭터는 이름표로 찾는다. 이 창에만 두고, 새로고침하거나 키를 지우면 사라진다. */
const schedules = new Map();
/** 마지막으로 받아 보았지만 새것을 두지 못한 까닭 { result, time }. result 는 Core 의 WeeklyBossAttempt 다. */
const attempts = new Map();
/** 비거나 줄었거나 풀리지 않아 앞의 것으로 되돌린 일정. 일정 탭에는 남아 있어도 다시 쓰지 않는다. */
const reverted = new WeakSet();
/** 그린 줄 { item, schedule, attempt, day }. 뒤의 셋이 그대로면 다시 그리지 않는다. */
const rows = new Map();
/** 놓인 줄의 이름표. */
let order = [];
/** 고르는 칸에서 보는 월드. 비면 전체다. */
let world = "";
let isPicking = false;
/** 고르는 칸을 채울 때 쓴 것. 그대로면 다시 채우지 않아 초점이 남는다. */
let filledWith = "";
/** 줄을 눌러 연 캐릭터의 이름표. 돌아오면 그 줄에 초점을 둔다. */
let opened;
/** 마지막으로 그리지 못해 알린 글. */
let undrawn;
/** 받는 중이면 멈추는 데 쓰는 것. */
let fetching;
/** 앞의 그리기. 늦게 온 옛 줄이 새 줄을 덮지 않게 차례로 그린다. */
let turn = Promise.resolve();
/** 키를 지우면 그리던 것까지 끊는다. */
let closing = new AbortController();
let handlers;

/** onRejectedKey 는 넥슨이 키를 거절했을 때, onOpen 은 줄을 눌렀을 때 그 캐릭터의 일정을 보스부터 보이게 부른다. */
export function open(given) {
    handlers = given;
    isPicking ||= picked().length === 0;
    const row = list.children[order.indexOf(opened)];
    opened = undefined;
    if (row) row.firstElementChild.focus();
    else element("weekly-boss-title").focus({ preventScroll: true });
    show();
}

/** 캐릭터 목록, 고른 것, 날짜, 일정 탭의 일정이 바뀌었을 수 있을 때. 넥슨은 부르지 않고 달라진 줄만 다시 그린다. */
export function show() {
    fillChoices();
    update();
    redraw();
}

/** 키를 지웠을 때. 받던 것도 끊는다. */
export function clear() {
    closing.abort();
    closing = new AbortController();
    fetching?.abort();
    fetching = undefined;
    for (const kept of [schedules, attempts, rows]) kept.clear();
    order = [];
    world = filledWith = "";
    opened = undefined;
    isPicking = false;
    for (const box of [worldList, choiceList, list]) box.replaceChildren();
    showCrystals([]);
    tell("");
    update();
}

/** 이 창에서 받은 가장 새 일정. */
export function scheduleOf({ ocid, label }) {
    const [mine, other] = [schedules.get(label), scheduleInTab(ocid)];
    return mine && !isNewer(other, mine) || reverted.has(other) ? mine : other;
}

/** 고를 수 있는 월드와 그 월드의 캐릭터. 이름이 비면 전체다. 고르기 화면의 월드는 바꾸지 않는다. 닉네임으로 추가한 캐릭터는 일정이 오지 않아 뺀다. */
const arrangedIn = world => arrange(picker.all().filter(({ isAdded }) => !isAdded), { ...picker.choices, world });

/** 숨긴 캐릭터는 고른 적이 있어도 뺀다. */
const picked = () => arrangedIn("").shown.filter(({ label }) => picker.choices.weeklyBoss.has(label));

/** 받아야 하는가. 일정은 자정에 새로 시작하므로 날이 바뀌었으면 15분이 안 됐어도 받는다. 일정 탭이 받는 중인 것은 또 부르지 않는다. */
function isDue(character) {
    if (isReceivingSchedule(character.ocid)) return false;
    const isFresh = time => isRecent(time) && isToday(time);
    const attempt = attempts.get(character.label);
    return !isFresh(scheduleOf(character)?.time) && !(attempt?.result === "Empty" && isFresh(attempt.time));
}

/** 다른 화면으로 옮겨 가도 이어서 받는다. */
async function receive() {
    const wanted = picked().filter(isDue);
    if (wanted.length === 0) {
        // 일정 탭이 받는 중이면 아직 받은 것이 아니다. 곧 그 줄이 바뀐다.
        tell(picked().some(({ ocid }) => isReceivingSchedule(ocid)) ? "" : texts.stillRecent);
        update();
        return;
    }
    tell("");
    const mine = fetching = new AbortController();
    isPicking = false;
    progress.max = wanted.length;
    showProgress(0);
    update();
    let reason = "";
    for (let start = 0; start < wanted.length && !reason; start += CALLS) {
        const group = wanted.slice(start, start + CALLS);
        // 그사이 일정 탭에서 받았으면 또 부르지 않는다.
        const labels = group.filter(isDue).map(({ label }) => label);
        let finished = start + group.length - labels.length;
        const { failure } = await receiveEach(
            labels,
            (label, stopping) => receiveOne(group.find(character => character.label === label), mine.signal, stopping),
            (label, body) => {
                if (fetching !== mine) return;
                if (body === undefined) {
                    attempts.set(label, { result: "Failed", time: new Date() });
                } else {
                    schedules.set(label, { body, time: new Date() });
                    attempts.delete(label);
                }
                showProgress(++finished);
            });
        // 그사이 키를 지웠다.
        if (fetching !== mine) return;
        if (failure?.isKeyRejected) {
            handlers.onRejectedKey(failure.message);
            return;
        }
        if (failure) reason = mine.signal.aborted ? texts.stopped : failure.isDailyLimit ? texts.dailyLimit : `${messageOf(failure)} ${texts.stoppedByError}`;
        await draw();
        if (fetching !== mine) return;
    }
    fetching = undefined;
    const failed = wanted.filter(({ label }) => attempts.get(label)?.result === "Failed").length;
    tell(reason || (failed > 0 ? withNumbers(texts.partlyFailedCount, failed) : ""));
    update();
    redraw();
}

/** 한 명의 일정. 그 캐릭터만의 오류면 undefined 고, 나머지도 안 될 오류면 던진다. */
async function receiveOne({ ocid }, signal, stopping) {
    try {
        return await callNexon(addressOf("scheduler", ocid), signal, { stopping, isBackground: true });
    } catch (error) {
        if (error.isLimited || error.isUnknownId) return undefined;
        throw error;
    }
}

async function redraw() {
    const failure = await draw();
    if (fetching) return;
    if (failure) tell(undrawn = messageOf(failure));
    // 다시 이어져 그렸으면 지운다. 받기에 관한 알림은 둔다.
    else if (notice.textContent === undrawn) tell("");
}

/** 앞의 그리기가 끝나면 달라진 줄을 그려 놓는다. 그리지 못한 까닭을 돌려준다. 받은 일정은 두어, 다시 열면 그리기만 한다. */
function draw() {
    const { signal } = closing;
    turn = turn.then(async () => {
        let failure;
        try {
            await drawRows(signal);
        } catch (error) {
            failure = error;
        }
        if (signal.aborted) return undefined;
        placeRows();
        return failure;
    });
    return turn;
}

async function drawRows(signal) {
    signal.throwIfAborted();
    const now = new Date();
    const behind = [];
    for (const character of picked()) {
        const { label } = character, row = rows.get(label), input = inputOf(character, now);
        if (row && ["schedule", "attempt", "day"].every(name => row[name] === input[name])) continue;
        if (input.schedule || input.attempt) behind.push({ character, input });
        else rows.set(label, { ...input, item: sample("row") });
    }
    let isReverted = false;
    for (let start = 0; start < behind.length; start += DRAWN) {
        const group = behind.slice(start, start + DRAWN);
        const items = await renderItems(group.map(({ input }) => input), now, signal);
        signal.throwIfAborted();
        for (const [index, { character, input }] of group.entries()) isReverted = !keep(character, input, items[index], now) || isReverted;
    }
    if (isReverted) await drawRows(signal);
}

/** 줄을 그리는 데 쓰는 것. 받은 적이 없는 줄은 날이 바뀌어도 그대로다. */
function inputOf(character, now) {
    const schedule = scheduleOf(character), attempt = attempts.get(character.label);
    // 날이 바뀌었거나 일정 탭에서 그 뒤에 새로 받았으면 지난 일이다.
    const isPast = !attempt || !isToday(attempt.time, now) || isNewer(schedule, attempt, now);
    return { schedule, attempt: isPast ? undefined : attempt.result, day: schedule && koreanDay(now) };
}

/** 그린 줄을 둔다. 새로 받은 것이 풀리지 않거나, 이번 주에 받아 둔 것이 있는데 비거나 줄어 왔으면 앞의 것으로 되돌리고 거짓을 돌려준다. */
function keep(character, input, item, now) {
    const { label } = character;
    const last = rows.get(label);
    const hasContent = last?.schedule && !("empty" in last.item.dataset) && isSameBossWeek(last.schedule.time, now);
    const result = "unreadable" in item.dataset ? "Failed" : "empty" in item.dataset && hasContent ? "Empty" : undefined;
    if (!result || input.schedule !== scheduleOf(character)) {
        rows.set(label, { ...input, item });
        return true;
    }
    reverted.add(input.schedule);
    attempts.set(label, { result, time: input.schedule.time });
    if (last?.schedule) schedules.set(label, last.schedule);
    else schedules.delete(label);
    return false;
}

/** 넥슨이 준 글을 그대로 이어 보내고 같은 차례의 줄을 받는다. 서버의 상한을 넘으면 반씩 나눠 보내고, 하나만으로도 넘으면 풀리지 않은 것이다. */
async function renderItems(inputs, now, signal) {
    const parts = inputs.map(({ schedule, attempt = "None" }) =>
        `{"attempt":"${attempt}"${schedule ? `,"fetched-at":"${schedule.time.toISOString()}","scheduler":${schedule.body}` : ""}}`);
    try {
        const content = await render("weekly-boss", `{"now":"${now.toISOString()}","schedules":[${parts}]}`, signal);
        return [...content.querySelectorAll("li")];
    } catch (error) {
        if (!error.isLimited || !inputs[0].schedule) throw error;
        if (inputs.length === 1) {
            const [item] = await renderItems([{ attempt: "Failed" }], now, signal);
            item.dataset.unreadable = "";
            return [item];
        }
        const half = Math.ceil(inputs.length / 2);
        return [...await renderItems(inputs.slice(0, half), now, signal), ...await renderItems(inputs.slice(half), now, signal)];
    }
}

/** 남은 것이 있는 줄을 앞에 놓는다. 받는 동안에는 자리를 바꾸지 않고, 그사이 더 고른 것은 뒤에 붙인다. */
function placeRows() {
    const shown = picked().filter(({ label }) => rows.has(label));
    const placeOf = ({ label }) => !fetching ? Number(rows.get(label).item.dataset.state) : order.includes(label) ? order.indexOf(label) : order.length;
    shown.sort((a, b) => placeOf(a) - placeOf(b));
    for (const { label, name, world, level } of shown) {
        const { item } = rows.get(label);
        item.querySelector("strong").textContent = name;
        item.querySelector(".affiliation-text").textContent = `${world} · Lv.${level}`;
    }
    const items = shown.map(({ label }) => rows.get(label).item);
    const focused = order[[...list.children].findIndex(item => item.contains(document.activeElement))];
    order = shown.map(({ label }) => label);
    list.hidden = items.length === 0;
    showCrystals(items);
    if (items.length === list.children.length && items.every((item, index) => item === list.children[index])) return;
    list.replaceChildren(...items);
    items[order.indexOf(focused)]?.firstElementChild.focus({ preventScroll: true });
}

/** 놓인 줄의 결정을 더한다. 이번 주의 보스를 아는 줄이 없으면 숨긴다. */
function showCrystals(items) {
    const counted = items.map(item => item.dataset.crystals).filter(Boolean);
    crystals.hidden = counted.length === 0;
    if (crystals.hidden) return;
    for (const [index, [value, note]] of tilesOf(counted, notes).entries()) [tiles[index][0].textContent, tiles[index][1].textContent] = [value, note];
    const partly = part("partly-counted");
    partly.hidden = counted.length === items.length;
    partly.textContent = withNumbers(texts.partlyCounted, items.length, counted.length);
}

function fillChoices() {
    if (!isPicking) return;
    const { worlds, chosen, shown } = arrangedIn(world);
    const next = JSON.stringify([worlds, chosen, shown.map(({ label, name, level }) => [label, name, level])]);
    if (next === filledWith) return;
    filledWith = next;
    const hadFocus = worldList.contains(document.activeElement);
    worldList.replaceChildren(...worlds.map(({ name, count }) => {
        const button = sample("world"), title = name || "전체";
        button.dataset.world = name;
        button.ariaPressed = name === chosen.name;
        button.ariaLabel = `${title}, 캐릭터 ${count}명`;
        [button.firstElementChild.textContent, button.lastElementChild.textContent] = [title, count];
        return button;
    }));
    if (hadFocus) worldList.querySelector("[aria-pressed=true]").focus({ preventScroll: true });
    choiceList.replaceChildren(...shown.map(({ label, name, level }) => {
        const choice = sample("choice"), [input, title, text] = choice.firstElementChild.children;
        input.value = label;
        [title.textContent, text.textContent] = [name, `Lv.${level}`];
        return choice;
    }));
}

/** 고른 것을 바꾼다. */
function pick(characters, isPicked) {
    for (const { label } of characters) picker.choices.weeklyBoss[isPicked ? "add" : "delete"](label);
    saveChoices(picker.choices);
    tell("");
    update();
    redraw();
}

function update() {
    const shown = picked(), labels = new Set(shown.map(({ label }) => label));
    element("weekly-boss-picked").textContent = withNumbers(texts.picked, shown.length);
    toggle.textContent = isPicking ? texts.pickClose : texts.pickOpen;
    toggle.ariaExpanded = isPicking;
    picking.hidden = !isPicking;
    part("added").hidden = !picker.all().some(({ isAdded }) => isAdded);
    for (const input of choiceList.querySelectorAll("input")) input.checked = labels.has(input.value);

    const hadFocus = [fetchButton, stopButton].includes(document.activeElement);
    const due = shown.filter(isDue).length;
    fetchButton.textContent = withNumbers(texts.fetch, due);
    fetchButton.classList.toggle("primary", due > 0);
    fetchButton.disabled = shown.length === 0;
    fetchButton.hidden = Boolean(fetching);
    part("fetching").hidden = !fetching;
    // 누른 버튼이 사라지면 초점을 잃는다.
    if (hadFocus) (fetching ? stopButton : fetchButton).focus({ preventScroll: true });
}

function showProgress(finished) {
    progress.value = finished;
    part("progress-text").textContent = withNumbers(texts.progress, finished, progress.max);
}

function tell(text) {
    notice.textContent = text;
    notice.hidden = text === "";
}

/** Core 의 글에 0 으로 적혀 온 수를 차례로 채운다. */
const withNumbers = (text, ...numbers) => text.replaceAll("0", () => numbers.shift());

screen.addEventListener("click", ({ target }) => {
    const button = target.closest("button");
    if (!button) return;
    if (button === fetchButton) receive();
    else if (button === stopButton) fetching?.abort();
    else if (button === toggle) {
        isPicking = !isPicking;
        fillChoices();
        update();
    } else if ("world" in button.dataset) {
        ({ world } = button.dataset);
        fillChoices();
        update();
    } else if (button === part("pick-all") || button === part("pick-none")) {
        pick(arrangedIn(world).shown, button === part("pick-all"));
    } else {
        opened = order[[...list.children].indexOf(button.closest("li"))];
        handlers.onOpen(picker.find(opened), "scheduler", undefined, true);
    }
});
choiceList.addEventListener("change", ({ target }) => pick([picker.find(target.value)], target.checked));

/** 창으로 돌아오면 날이 바뀌었을 수 있고, 다른 창에서 고른 것을 바꿨을 수 있다. 고른 것은 picker.js 가 먼저 맞춰 둔다. */
function showIfOpen() {
    if (!document.hidden && !screen.hidden && !picker.isEmpty()) show();
}
for (const name of ["focus", "storage"]) window.addEventListener(name, showIfOpen);
document.addEventListener("visibilitychange", showIfOpen);
// 켜 둔 채 15분이 지나거나 날이 바뀌면 버튼의 호출 수와 줄이 달라진다.
setInterval(() => fetching || showIfOpen(), 60_000);
