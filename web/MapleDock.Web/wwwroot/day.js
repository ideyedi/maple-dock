// 기록의 "이날 보기". 지난 하루의 개요와 장비를 보인다. 최신 값과 섞이지 않게 받은 응답과 화면을 여기에만 두고, 캐릭터를 옮기면 버린다.
import { watchBanner } from "./banner.js";
import { showGear, watchGear } from "./equipment.js";
import { render } from "./fragments.js";
import { callNexon, receiveEach } from "./nexon.js";
import { recordedDates } from "./records.js";

/** 받아 둔 채로 남길 날의 수. 보고 있는 날도 센다. */
const MAX_DAYS = 5;

const panel = document.getElementById("panel-day");
const bar = document.getElementById("day-bar");
const [earlier, later, latest] = bar.querySelectorAll("button");

/** 날짜마다 받은 응답과 탭마다의 화면. 본 지 오래된 것이 앞이다. */
const days = new Map();
/** 기록이 있는 날. 이른 날부터다. */
let dates = [];
/** dates 를 읽는 중이거나 읽은 것. 모든 줄을 읽어야 해서 기록이 늘었을 때만 다시 읽는다. */
let reading;
/** 보고 있는 날 { ocid, date, closing, turn }. turn 은 그날의 탭을 차례로 받게 한다. */
let shown;
/** 마지막으로 연 것. */
let wanted;

/** 그날의 한 탭을 받아 붙인다. 저장한 기록은 필드를 줄인 것이라 그날의 응답(names)을 다시 받는다. 다른 날을 열면 받던 것을 끊고, 같은 날이면 받던 것을 기다려 거듭 부르지 않는다. picks 는 장비에서 고른 것이고 최신 값의 화면과 함께 쓴다. */
export function showDay(ocid, date, page, names, picks) {
    if (shown?.date !== date) {
        shown?.closing.abort();
        shown = { ocid, date, closing: new AbortController(), turn: Promise.resolve() };
    }
    panel.setAttribute("aria-labelledby", `tab-${page}`);
    point();
    readDates(ocid);

    const mine = wanted = {}, { signal } = shown.closing, { responses, contents } = keep(date);
    return shown.turn = shown.turn.catch(() => {}).then(async () => {
        // 기다리는 사이 다른 탭이나 다른 날을 열었으면 부르지 않는다.
        if (mine !== wanted) return;
        contents[page] ??= await receive(responses, { ocid, date, page, names, picks }, signal);
        if (mine !== wanted) return;
        // 받아 둔 날은 그사이 다른 날에서 고른 것을 모른다.
        const gear = contents[page].querySelector(".gear");
        if (gear) showGear(gear, picks);
        panel.replaceChildren(contents[page]);
    });
}

async function receive(responses, { ocid, date, page, names, picks }, signal) {
    const { received, failure } = await receiveEach(names.filter(name => !(name in responses)), (name, stopping) =>
        callNexon(`character/${name}?${new URLSearchParams({ ocid, date })}`, signal, { stopping }).catch(error => {
            // 서버에 그날의 것이 없으면 비어 온 것과 같다.
            if (error.isAbsent) return "null";
            throw error;
        }));
    Object.assign(responses, received);
    if (failure) throw failure;
    const parts = names.map(name => `"${name}":${responses[name]}`);
    const content = (await render(page, `{"is-past":true,${parts}}`, signal)).querySelector("[data-page]");
    // 지난 하루에는 조회 시각이 없다.
    content.querySelector(".note")?.remove();
    const gear = content.querySelector(".gear");
    if (gear) watchGear(gear, picks);
    const banner = content.querySelector(".banner");
    if (banner) watchBanner(banner);
    return content;
}

function readDates(ocid) {
    if (reading) return;
    const mine = reading = recordedDates(ocid);
    mine.then(found => {
        if (mine !== reading) return;
        dates = found;
        point();
    }, () => {
        if (mine === reading) reading = undefined;
    });
}

/** 기록이 늘었을 수 있다. 지난 하루를 보는 중이면 앞뒤 버튼이 갈 날도 달라지므로 바로, 아니면 다음에 날을 열 때 다시 읽는다. */
export function forgetDates() {
    reading = undefined;
    if (shown && !bar.hidden) readDates(shown.ocid);
}

/** 받던 것을 끊고 모두 버린다. */
export function forget() {
    shown?.closing.abort();
    shown = wanted = undefined;
    days.clear();
    dates = [];
    forgetDates();
    panel.replaceChildren();
}

function keep(date) {
    const day = days.get(date) ?? { responses: {}, contents: {} };
    days.delete(date);
    if (days.size === MAX_DAYS) days.delete(days.keys().next().value);
    days.set(date, day);
    return day;
}

/** 앞뒤 버튼이 갈 날을 적는다. 갈 날이 없으면 누르지 못하므로 초점을 옆 버튼으로 옮긴다. */
function point() {
    const { date } = shown, held = document.activeElement;
    for (const [button, to] of [[earlier, dates.findLast(day => day < date)], [later, dates.find(day => day > date)]]) {
        button.dataset.day = to ?? "";
        button.disabled = !to;
    }
    if ([earlier, later].includes(held) && held.disabled) [earlier, later, latest].find(button => !button.disabled).focus();
}
