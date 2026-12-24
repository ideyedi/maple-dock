// 기록의 "이날 보기". 지난 하루의 개요와 장비를 보인다. 최신 값과 섞이지 않게 받은 응답과 화면을 여기에만 두고, 캐릭터를 옮기면 버린다.
import { watchBanner } from "./banner.js";
import { watchGear } from "./equipment.js";
import { render } from "./fragments.js";
import { callNexon, receiveEach } from "./nexon.js";
import { recordedDates } from "./records.js";

/** 받아 둔 채로 남길 날의 수. 보고 있는 날도 센다. */
const MAX_DAYS = 5;
/** 데스크톱의 GameDateText.LongText. Intl 의 한국어 요일은 브라우저마다 모양이 다르다. */
function longText(date) {
    const day = new Date(date);
    return `${day.getUTCFullYear()}년 ${day.getUTCMonth() + 1}월 ${day.getUTCDate()}일 (${"일월화수목금토"[day.getUTCDay()]})`;
}

const panel = document.getElementById("panel-day");
const [earlier, later] = document.querySelectorAll("#day-bar .icon");
const title = document.querySelector("#day-bar span");

/** 날짜마다 받은 응답과 탭마다의 화면. 본 지 오래된 것이 앞이다. */
const days = new Map();
/** 기록이 있는 날. 이른 날부터다. */
let dates = [];
let closing;

/** 그날의 한 탭을 받아 붙인다. 저장한 기록은 필드를 줄인 것이라 그날의 응답(names)을 다시 받는다. 새로 부르면 앞의 것은 끊는다. */
export async function showDay(ocid, date, page, names) {
    closing?.abort();
    const { signal } = closing = new AbortController();
    panel.setAttribute("aria-labelledby", `tab-${page}`);
    title.textContent = `${longText(date)} 기록`;
    point(date);
    recordedDates(ocid).then(found => {
        if (signal.aborted) return;
        dates = found;
        point(date);
    }, () => {});

    const { responses, contents } = keep(date);
    if (!(page in contents)) {
        const { received, failure } = await receiveEach(names.filter(name => !(name in responses)), (name, stopping) =>
            callNexon(`character/${name}?${new URLSearchParams({ ocid, date })}`, signal, { stopping }));
        Object.assign(responses, received);
        if (failure) throw failure;
        const parts = names.map(name => `"${name}":${responses[name]}`);
        const content = (await render(page, `{"is-past":true,${parts}}`, signal)).querySelector("[data-page]");
        // 지난 하루에는 조회 시각이 없다.
        content.querySelector(".note")?.remove();
        const gear = content.querySelector(".gear");
        if (gear) watchGear(gear);
        const banner = content.querySelector(".banner");
        if (banner) watchBanner(banner);
        contents[page] = content;
    }
    if (!signal.aborted) panel.replaceChildren(contents[page]);
}

/** 받던 것을 끊고 모두 버린다. */
export function forget() {
    closing?.abort();
    days.clear();
    dates = [];
    panel.replaceChildren();
}

function keep(date) {
    const day = days.get(date) ?? { responses: {}, contents: {} };
    days.delete(date);
    if (days.size === MAX_DAYS) days.delete(days.keys().next().value);
    days.set(date, day);
    return day;
}

/** 앞뒤 버튼이 갈 날을 적는다. 갈 날이 없으면 누르지 못한다. */
function point(date) {
    for (const [button, to] of [[earlier, dates.findLast(day => day < date)], [later, dates.find(day => day > date)]]) {
        button.dataset.day = to ?? "";
        button.disabled = !to;
    }
}
