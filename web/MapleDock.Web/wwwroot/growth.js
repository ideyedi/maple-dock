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
        choose(content, pressed(previous).dataset.range, presetIn(previous));
        if (previous.contains(document.activeElement)) lost = document.activeElement;
    }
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

/** 없어진 버튼과 같은 일을 하는 것. 채우기와 멈추기는 서로 자리를 바꾼다. */
function sameAs(content, { dataset: { range, preset } }) {
    const selector = range !== undefined ? `[data-range="${range}"]` : preset !== undefined ? `[data-preset="${preset}"]` : "[data-part=fill], [data-part=stop]";
    return [...content.querySelectorAll(selector)].find(isVisible);
}
