// 성장 탭의 화면. 서버가 모두 그려 둔 기간과 프리셋 가운데 고른 것을 보이고, 채우기가 얼마나 됐는지 알린다. 받기는 records.js 가 맡는다.
import { leftToday, limitText } from "./nexon.js";
import { currentFill, fill, noticeOf, planOf, stop } from "./records.js";
export { forget, readGrowth as read } from "./records.js";

/** 다시 그리면서 떼어 낸 화면에서 초점이 있던 버튼. updateGrowth 가 새 화면의 같은 버튼으로 옮긴다. */
let lost;

const pressed = content => content.querySelector("[data-range][aria-pressed=true]");

/** 새로 그린 화면을 붙이기 전에 부른다. 고른 기간과 프리셋은 앞의 화면(previous)에서 옮긴다. handlers 는 records.js 의 fill 에 넘기고, 그 가운데 onProgress 는 updateGrowth 를 부른다. */
export function watchGrowth(content, previous, { ocid, basic, ...handlers }) {
    if (previous) {
        content.dataset.picked = previous.dataset.picked ?? "";
        choose(content, pressed(previous).dataset.range, presetIn(previous));
        if (previous.contains(document.activeElement)) lost = document.activeElement;
    } else choose(content, pressed(content).dataset.range, "");
    watchCharts(content);
    content.addEventListener("click", ({ target: { dataset } }) => {
        const { range } = pressed(content).dataset;
        if ("range" in dataset) {
            choose(content, dataset.range, presetIn(content));
            handlers.onProgress();
        } else if ("preset" in dataset) choose(content, range, dataset.preset);
        else if (dataset.part === "stop") stop();
        else if (dataset.part === "fill") fill({ ocid, basic, range, plan: planOf(content, range) }, handlers);
    });
}

/** 보이는 기간에서 고른 프리셋. 전체면 빈 글자다. */
const presetIn = content => content.querySelector(".growth-panels:not([hidden]) [data-preset][aria-pressed=true]")?.dataset.preset ?? "";

/** 그 기간에 고른 프리셋의 기록이 없으면 전체로 돌아간다. */
function choose(content, range, preset) {
    for (const button of content.querySelectorAll("[data-range]")) button.ariaPressed = button.dataset.range === range;
    for (const panels of content.querySelectorAll(".growth-panels")) {
        panels.hidden = panels.dataset.records !== range;
        if (panels.hidden) continue;
        const buttons = [...panels.querySelectorAll("[data-preset]")];
        const shown = buttons.some(button => button.dataset.preset === preset) ? preset : "";
        for (const button of buttons) button.ariaPressed = button.dataset.preset === shown;
        for (const part of panels.querySelectorAll(".power-part")) part.hidden = (part.dataset.power ?? "") !== shown;
    }
    showPicks(content);
}

/** 차트마다 고를 수 있는 날 [{ date, text }]. 이른 날부터다. 값이 비어 온 날은 없다. */
const daysOf = new WeakMap();

/** 차트가 쓰는 칸. GrowthModel 의 Values 를 본다. */
const COLUMNS = { power: 1, level: 3, daily: 4 };

function daysIn(content, chart) {
    if (!daysOf.has(chart)) {
        const { chart: kind, first, last } = chart.dataset, { power } = chart.parentElement.dataset;
        daysOf.set(chart, content.dataset.values.split("|").map(line => line.split(";"))
            .filter(line => line[0] >= first && line[0] <= last && line[COLUMNS[kind]] && (!power || line[2] === power))
            .map(line => ({ date: line[0], text: line[COLUMNS[kind]] })));
    }
    return daysOf.get(chart);
}

/** 가리킨 자리에서 가장 가까운 날. 첫날이 0, 마지막 날이 1 이고, 두 날의 한가운데면 뒤의 날이다. 앱의 ChartDay.Nearest 와 같다. */
export function nearest(days, at) {
    const first = Date.parse(days[0].date), aimed = first + Math.min(Math.max(at, 0), 1) * (Date.parse(days.at(-1).date) - first);
    const gap = ({ date }) => Math.abs(Date.parse(date) - aimed);
    return days.reduceRight((found, day) => gap(day) < gap(found) ? day : found);
}

/** 누르거나 화살표로 고른 날. 차트 셋에서 하나뿐이라 뿌리에 `power 2026-12-21` 로 적고, 그날이 없는 기간이나 프리셋에서는 고르지 않은 것과 같다. */
function pickedIn(content, chart) {
    const [kind, date] = (content.dataset.picked ?? "").split(" ");
    return kind === chart.dataset.chart ? daysIn(content, chart).find(day => day.date === date) : undefined;
}

function showPicks(content) {
    for (const chart of content.querySelectorAll(".growth-panels:not([hidden]) [data-chart]")) showPick(content, chart);
}

/** 고르거나 가리킨(aimed) 날의 값. 없으면 가장 최근 값이고 세로선이 없다. 이날 보기는 고른 날에만 있다. */
function showPick(content, chart, aimed) {
    const days = daysIn(content, chart), picked = pickedIn(content, chart), marked = picked ?? aimed, day = marked ?? days.at(-1);
    const [line, button] = chart.previousElementSibling.children;
    line.textContent = `${day.date.slice(2).replace(/-0?/g, ".")}\u00a0· ${day.text}`;
    button.dataset.day = picked?.date ?? "";
    // 배포 전부터 열려 있던 창에서는 다른 날로 가게 되어 숨겨 보낸다.
    button.hidden = false;
    button.style.visibility = picked ? "" : "hidden";
    Object.assign(chart, { ariaValueMin: 0, ariaValueMax: days.length - 1, ariaValueNow: days.indexOf(day), ariaValueText: line.textContent });
    const [first, last] = [days[0], days.at(-1)].map(({ date }) => Date.parse(date));
    chart.querySelector(".pick").setAttribute("d", marked ? `M${first === last ? 500 : (Date.parse(marked.date) - first) / (last - first) * 1000} 0V100` : "");
}

/** 가리키면 그날의 값을 보이고, 누르거나 화살표로 옮기면 고른다. 넥슨은 부르지 않는다. */
function watchCharts(content) {
    /** 누른 채인 차트. 다른 데서 누르고 와서 뗀 것은 고르지 않는다. */
    let held;
    const chartOf = ({ target }) => target.closest("[data-chart]");
    const pick = (chart, day) => {
        content.dataset.picked = day ? `${chart.dataset.chart} ${day.date}` : "";
        showPicks(content);
    };
    const dayAt = (chart, { clientX }) => {
        const { left, width } = chart.querySelector("svg").getBoundingClientRect();
        return nearest(daysIn(content, chart), (clientX - left) / width);
    };
    content.addEventListener("pointerdown", event => held = event.button === 0 ? chartOf(event) : undefined);
    content.addEventListener("pointermove", event => {
        const chart = chartOf(event);
        if (chart) showPick(content, chart, dayAt(chart, event));
    });
    content.addEventListener("pointerout", event => {
        const chart = chartOf(event);
        if (chart && !chart.contains(event.relatedTarget)) showPick(content, chart);
    });
    // 위아래로 밀기 시작하면 브라우저가 가져가고 pointerup 은 오지 않는다.
    content.addEventListener("pointerup", event => {
        const chart = chartOf(event);
        if (!chart || chart !== held) return;
        const day = dayAt(chart, event);
        pick(chart, day === pickedIn(content, chart) ? undefined : day);
        if (event.pointerType === "mouse") showPick(content, chart, day);
    });
    content.addEventListener("keydown", event => {
        const chart = chartOf(event);
        if (!chart || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey) return;
        // 이날 보기가 차트보다 앞에 있어 다음 Tab 으로는 닿지 않는다.
        if (event.key === "Enter" && pickedIn(content, chart)) chart.previousElementSibling.querySelector("button").click();
        // 가리켰거나 방금 놓은 날도 줄에 적힌 그날에서 옮긴다.
        const days = daysIn(content, chart), at = Number(chart.ariaValueNow);
        const to = { ArrowLeft: at - 1, ArrowRight: at + 1, Home: 0, End: days.length - 1 }[event.key];
        if (to === undefined) return;
        event.preventDefault();
        pick(chart, days[Math.min(Math.max(to, 0), days.length - 1)]);
    });
}

/** 고른 기간에 채울 것이 없으면 있는 가장 짧은 기간을 고른다. 기록이 가리킨, 더 받을 것이 있는 날을 먼저 찾는다. */
export function showUnfilled(content) {
    const ranges = [pressed(content), ...content.querySelectorAll("[data-range]")];
    const found = ranges.find(({ dataset }) => dataset.detailCount > 0) ?? ranges.find(({ dataset }) => dataset.dayCount > 0);
    if (found) choose(content, found.dataset.range, presetIn(content));
}

/** 기간 옆의 상태와 버튼, 그 아래의 알림을 맞춘다. 화면에 붙은 뒤에 부른다. isOld 는 화면이 지금의 기록으로 그린 것이 아닌가이고, 그러면 맞지 않는 상태와 기록이 없다는 안내를 보이지 않는다. 채우는 동안에도 누를 버튼이 없어 안내를 숨긴다. */
export function updateGrowth(content, ocid, isOld) {
    const held = lost ?? (content.contains(document.activeElement) ? document.activeElement : undefined);
    lost = undefined;
    const part = name => content.querySelector(`[data-part="${name}"]`);
    const filling = currentFill();
    const isMine = filling?.ocid === ocid;
    const { dayCount, detailCount, status } = pressed(content).dataset;
    const progress = content.querySelector("progress");
    for (const item of [progress, part("progress-text"), part("stop")]) item.hidden = !isMine;
    if (isMine) {
        progress.max = filling.total;
        progress.value = filling.finished;
        part("progress-text").textContent = `${filling.title} ${filling.finished} / ${filling.total}일`.trim();
    }
    part("status").textContent = isMine ? "" : filling ? "다른 캐릭터의 기록을 채우는 중입니다." : isOld ? "" : status + limitOf(pressed(content).dataset);
    for (const guide of content.querySelectorAll(".guide")) guide.hidden = isOld || Boolean(filling);
    // 다 채웠으면 남은 것이 있는지는 다시 그려야 안다. 하다 만 것은 바로 이어서 채울 수 있다.
    const notice = noticeOf(ocid);
    part("fill").hidden = Boolean(filling) || isOld && !notice || Number(dayCount) + Number(detailCount) === 0;
    // 같은 글자면 두어 화면 읽기가 다시 읽지 않는다.
    if (part("notice").textContent !== notice) part("notice").textContent = notice;
    if (held && !(content.contains(held) && isVisible(held))) (sameAs(content, held) ?? pressed(content)).focus({ preventScroll: true });
}

/** 심볼·HEXA 처럼 더 받는 것은 빈 날을 다 채운 뒤에 받으므로, 빈 날이 있으면 그것이 며칠까지 되는지 적는다. 빈 날은 다 되고 더 받는 것만 넘치면 며칠인지는 적지 않는다. 채우다 더 받을 날이 늘 수 있다. */
function limitOf(dataset) {
    const [days, dayCalls, details, detailCalls] = ["dayCount", "dayCalls", "detailCount", "detailCalls"].map(name => Number(dataset[name]));
    const left = leftToday();
    if (days > 0 && dayCalls <= left && left < dayCalls + detailCalls) return " · 오늘은 빈 날까지만 채울 수 있습니다";
    return days > 0 ? limitText(days, dayCalls, detailCalls) : limitText(details, detailCalls);
}

const isVisible = button => button.offsetParent !== null;

/** 없어진 버튼이나 차트와 같은 일을 하는 것. 채우기와 멈추기는 서로 자리를 바꾼다. */
function sameAs(content, { dataset: { range, preset, chart, day } }) {
    const selector = range !== undefined ? `[data-range="${range}"]` : preset !== undefined ? `[data-preset="${preset}"]`
        : chart !== undefined ? `[data-chart="${chart}"]` : day !== undefined ? `[data-day="${day}"]` : "[data-part=fill], [data-part=stop]";
    return [...content.querySelectorAll(selector)].find(isVisible);
}
