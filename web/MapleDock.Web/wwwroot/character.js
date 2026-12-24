import { isLook, watchBanner } from "./banner.js";
import { watchGear } from "./equipment.js";
import { showUrgent, watchKinds } from "./expiration.js";
import { render } from "./fragments.js";
import { callNexon, messageOf } from "./nexon.js";
import { watchSchedule } from "./scheduler.js";
import { openSkills } from "./skills.js";

/** 탭마다 드는 넥슨 응답. */
const PAGES = {
    overview: ["basic", "stat"],
    equipment: ["basic", "item-equipment"],
    symbols: ["basic", "symbol-equipment"],
    hexa: ["basic", "hexamatrix", "hexamatrix-stat"],
    scheduler: ["basic", "scheduler", "stat"],
    // 껍데기에 드는 것이다. 스킬은 receiveSkills 가 받는다.
    skills: ["basic"],
};
/** 받아 둔 채로 남길 캐릭터 수. 보고 있는 캐릭터도 센다. */
const MAX_SEEN = 5;

const element = id => document.getElementById(id);
const screen = element("character");
const tabList = screen.querySelector("[role=tablist]");
const tabs = [...tabList.querySelectorAll("[role=tab]")];
const refresh = element("refresh");
const notice = element("notice");
const guides = ["page-loading", "page-empty", "page-offline"].map(element);

/** 보고 있는 캐릭터. 다른 캐릭터를 열면 새로 만든다. */
let view;
/** 앞서 본 캐릭터가 받아 둔 것과 떼어 낸 화면. ocid 로 찾고, 본 지 오래된 것이 앞이다. 이 창의 메모리에만 있다. */
const seen = new Map();

/** 앞서 본 캐릭터를 다시 열면 받아 둔 화면을 그대로 보인다. onBasic 은 새로 받은 이름과 레벨을, onLook 은 캐릭터 그림을, onRejectedKey 는 키가 거절된 까닭을 받는다. */
export function open(ocid, { onBasic, onLook, onRejectedKey }) {
    if (view?.ocid !== ocid) {
        leave();
        const { panels = {}, ...kept } = seen.get(ocid) ?? { page: "overview", responses: {}, times: {}, scrolled: {} };
        seen.delete(ocid);
        if (seen.size === MAX_SEEN) seen.delete(seen.keys().next().value);
        view = {
            ...kept,
            ocid, onBasic, onLook, onRejectedKey,
            closing: new AbortController(),
            fetching: new Set(),
            turn: Promise.resolve(),
            error: undefined,
        };
        // 배너의 자리는 다시 붙은 것을 banner.js 의 ResizeObserver 가 보고 정한다.
        for (const [page, content] of Object.entries(panels)) panel(page).append(content);
    }
    select(view.page);
    tabs.find(tab => tab.dataset.page === view.page).focus({ preventScroll: true });
}

/** 보던 것과 남겨 둔 것을 모두 버린다. */
export function close() {
    drop();
    seen.clear();
}

/** 목록에서 사라진 캐릭터를 버린다. */
export function keepOnly(ocids) {
    for (const ocid of seen.keys()) {
        if (!ocids.includes(ocid)) seen.delete(ocid);
    }
    if (view && !ocids.includes(view.ocid)) drop();
}

/** 다른 캐릭터로 옮겨 간다. 하나라도 받았으면 화면을 떼어 남겨 둔다. */
function leave() {
    if (!view) return;
    const { ocid, page, responses, times, scrolled } = view;
    if (Object.keys(times).length > 0) {
        const panels = {};
        for (const name of Object.keys(PAGES)) {
            panels[name] = new DocumentFragment();
            panels[name].append(...panel(name).childNodes);
        }
        seen.set(ocid, { page, responses, times, scrolled, panels });
    }
    drop();
}

/** 받던 것을 끊고 화면을 비운다. */
function drop() {
    view?.closing.abort();
    view = undefined;
    for (const page of Object.keys(PAGES)) panel(page).replaceChildren();
}

const panel = page => element(`panel-${page}`);
const scrolls = page => [...panel(page).querySelectorAll(".scroll")];

/** 받아 둔 화면이 있으면 보던 자리까지 그대로 보이고, 처음 여는 탭만 받는다. */
function select(page) {
    view.page = page;
    view.error = undefined;
    if (!view.times[page] || page === "skills" && !view.skills?.isComplete()) fetchPage(page);
    update();
    const at = view.scrolled[page];
    if (!at) return;
    window.scrollTo(0, at.top);
    for (const [index, box] of scrolls(page).entries()) box.scrollTop = at.boxes[index];
}

// 화면을 떼거나 숨기면 자리를 잃어 밀 때마다 적어 둔다. 칸의 scroll 은 위로 퍼지지 않아 내려올 때 듣는다. 휴대폰 폭에서는 칸 대신 문서를 민다.
document.addEventListener("scroll", () => {
    if (view && !screen.hidden) view.scrolled[view.page] = { top: window.scrollY, boxes: scrolls(view.page).map(box => box.scrollTop) };
}, { capture: true, passive: true });

/** 앞의 받기가 끝나기를 기다렸다가 받는다. 다른 캐릭터로 옮겨 갔으면 늦게 온 것을 버린다. */
function fetchPage(page, { isRefresh = false } = {}) {
    const mine = view;
    if (mine.fetching.has(page)) return;
    mine.fetching.add(page);
    mine.error = undefined;
    mine.turn = mine.turn.then(async () => {
        try {
            // 저절로 받을 때는, 차례가 왔을 때 다른 탭을 보고 있으면 부르지 않는다.
            if (mine === view && (isRefresh || mine.page === page)) await (page === "skills" ? receiveSkills(mine) : receive(mine, page, isRefresh));
        } catch (error) {
            if (mine !== view) return;
            if (error.isKeyRejected) {
                mine.onRejectedKey(error.message);
                return;
            }
            // 다른 탭으로 옮겨 갔으면 알리지 않는다. 돌아오면 다시 받는다.
            if (mine.page === page) mine.error = error;
        } finally {
            mine.fetching.delete(page);
            if (mine === view) update();
        }
    });
}

async function receive(mine, page, isRefresh) {
    const { signal } = mine.closing;
    // 하나가 실패하면 차례를 기다리던 나머지는 보내지 않는다.
    const failing = new AbortController();
    const query = new URLSearchParams({ ocid: mine.ocid });
    const wanted = PAGES[page].filter(name => isRefresh || !(name in mine.responses));
    const responses = { ...mine.responses };
    try {
        await Promise.all(wanted.map(async name => responses[name] = await callNexon(`character/${name}?${query}`, signal, { stopping: failing.signal })));
    } catch (error) {
        failing.abort();
        throw error;
    }
    const json = `{${Object.entries(responses).map(([name, body]) => `"${name}":${body}`)}}`;
    const content = await render(page, json, signal);
    if (mine !== view) return;
    mine.responses = responses;
    mine.times[page] = new Date();
    // 장비를 받으면 개요의 점검과 요약도 함께 온다.
    for (const part of content.querySelectorAll("[data-page]")) show(part);
    if (page === "overview" && mine.times.equipment) matchEquipment();
    if (!wanted.includes("basic")) return;
    const { character_name: name, character_level: level } = JSON.parse(responses.basic);
    mine.onBasic(name, level);
}

/** 스킬은 응답이 열둘이라 껍데기를 먼저 붙이고 온 묶음부터 보인다. 무엇을 다시 받을지는 skills.js 가 고른다. */
async function receiveSkills(mine) {
    if (!mine.skills) {
        await receive(mine, "skills", false);
        if (mine !== view) return;
        mine.skills = openSkills(panel("skills").firstElementChild);
        update();
    }
    const { signal } = mine.closing;
    const call = (name, stopping) => callNexon(skillAddress(name, mine.ocid), signal, { stopping });
    await mine.skills.receive(call, (name, body) => render(name, body, signal), () => {
        if (mine === view) update();
    });
}

function skillAddress(name, ocid) {
    if (name === "link-skill") return `character/link-skill?${new URLSearchParams({ ocid })}`;
    return `character/skill?${new URLSearchParams({ ocid, character_skill_grade: name.replace("skill-", "") })}`;
}

function show(content) {
    const { page } = content.dataset;
    for (const slot of content.querySelectorAll(".fetched")) slot.textContent = fetchedText(view.times[page]);
    const gear = content.querySelector(".gear");
    if (gear) watchGear(gear);
    const schedule = content.querySelector(".schedule");
    if (schedule) watchSchedule(schedule, panel(page).querySelector(".schedule"));
    const look = content.querySelector(".look");
    const { onLook } = view;
    look?.addEventListener("load", () => {
        if (isLook(look)) onLook(look);
    }, { once: true });
    const scrolled = panel(page).querySelector(".scroll")?.scrollTop;
    panel(page).replaceChildren(content);
    if (scrolled) panel(page).querySelector(".scroll")?.scrollTo(0, scrolled);
    watchBanner(content.querySelector(".banner"));
}

/** 개요만 새로 받았을 때 장비 탭에도 있는 이름과 레벨을 맞춘다. */
function matchEquipment() {
    for (const part of ["h2", ".affiliation-text", ".experience"]) {
        panel("equipment").querySelector(part).replaceWith(panel("overview").querySelector(part).cloneNode(true));
    }
}

const fetchedText = time => `${time.getMonth() + 1}월 ${time.getDate()}일 ${[time.getHours(), time.getMinutes()].map(number => String(number).padStart(2, "0")).join(":")} 조회`;

function update() {
    const { page, times, fetching, error } = view;
    for (const tab of tabs) {
        const isSelected = tab.dataset.page === page;
        tab.ariaSelected = isSelected;
        tab.tabIndex = isSelected ? 0 : -1;
        panel(tab.dataset.page).hidden = !isSelected || !times[page];
    }
    showUrgent(view.urgent);
    const isFetching = fetching.size > 0;
    if (view.skills) {
        view.skills.update(isFetching);
        const time = view.skills.fetchedAt();
        const slot = panel("skills").querySelector(".fetched");
        slot.textContent = isFetching ? "불러오는 중" : time ? fetchedText(time) : "";
        slot.parentElement.hidden = slot.textContent === "";
    }
    refresh.disabled = isFetching;
    refresh.querySelector("span").textContent = isFetching ? "불러오는 중" : "새로고침";
    notice.hidden = !error;
    notice.textContent = error ? messageOf(error) : "";
    const guide = times[page] ? undefined : isFetching ? "page-loading" : error?.isOffline ? "page-offline" : "page-empty";
    for (const item of guides) item.hidden = item.id !== guide;
}

screen.addEventListener("click", event => {
    const button = event.target.closest("button");
    if (!button) return;
    if ("page" in button.dataset) select(button.dataset.page);
    else if (button === refresh || button.dataset.action === "refresh") {
        fetchPage(view.page, { isRefresh: true });
        update();
    } else if ("summary" in button.dataset) copySummary(button);
});

// 탭은 화살표로 옮겨 다니고 Enter 나 Space 로 연다. 지나가기만 한 탭의 자료를 받지 않는다.
tabList.addEventListener("keydown", event => {
    const at = tabs.indexOf(document.activeElement);
    const next = { ArrowLeft: at - 1, ArrowRight: at + 1, Home: 0, End: -1 }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    tabs.at(next % tabs.length).focus();
});

async function copySummary(button) {
    try {
        await navigator.clipboard.writeText(button.dataset.summary);
    } catch {
        // 브라우저가 막았으면 복사했다고 알리지 않는다.
        return;
    }
    button.textContent = "요약 복사됨";
    setTimeout(() => button.textContent = "요약 복사", 1500);
}
