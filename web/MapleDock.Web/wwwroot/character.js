import { arrange as arrangeBanner, watchBanner } from "./banner.js";
import { recentDays } from "./enhancement-history.js";
import { dummyOf } from "./dummies.js";
import { showGear, watchGear } from "./equipment.js";
import { showUrgent, watchKinds } from "./expiration.js";
import { render } from "./fragments.js";
import { watchCores, watchHyper } from "./hexa.js";
import { Failure, callNexon, callRoute, fetchNexon, fetchedText, isNewer, isRecent, koreanDay, messageOf, notLoaded, receiveEach, unreadable, updateMinutes } from "./nexon.js";
import { POTIONS, dueResponses, isToday, readPotions, seek, showBosses, stopSeeking, watchSchedule } from "./scheduler.js";
import { openSkills } from "./skills.js";
import { watchSymbols } from "./symbols.js";
import { UNION, isUnion, trim } from "./union.js";

const EXPIRING = ["item-equipment", "pet-equipment", "cashitem-equipment"];
const HEXA = ["hexamatrix", "hexamatrix-stat"];
const LOADOUT = ["hyper-stat", "ability", "set-effect"];
/** 내 키가 있으면 개요를 그린 뒤에 이어 받는 것. 점검과 요약의 스타포스, 만료 탭의 배지에 쓴다. */
const GEAR = ["item-equipment"];
/**
 * 탭마다 쓰는 넥슨 응답. calls 는 그 탭이 받는 것(부르는 차례), optional 은 그 가운데 없어도 그리는 것,
 * extras 는 다른 탭에서 받아 두었으면 함께 보내는 것, dated 는 조회 시각을 셀 것(없으면 calls), past 는 지난 하루를 볼 때 받는 그날의 것, countsDays 는 만료까지 남은 날을 세는가, needsKey 는 내 키로만 받는 까닭이다.
 * days 와 records 는 넥슨이 아니라 이 브라우저에 둔 날짜별 기록이다. 탭마다 줄이는 것이 달라 따로 둔다.
 */
const PAGES = {
    overview: { calls: ["basic", "stat"], optional: ["stat"], extras: [...EXPIRING, "symbol-equipment", "hexamatrix", "scheduler", "ability"], past: ["basic", "stat"], countsDays: true },
    // 새로고침하면 배너의 레벨과 경험치도 새로 받는다.
    equipment: { calls: ["basic", "item-equipment"], dated: ["item-equipment"], past: ["basic", "item-equipment"] },
    // 껍데기에 드는 것이다. 스킬은 receiveSkills 가 받는다.
    skills: { calls: ["basic"], needsKey: "스킬은 캐릭터마다 넥슨을 열두 번 불러야 해 내 API 키로만 받습니다. 키를 넣으면 이 캐릭터의 스킬을 볼 수 있습니다." },
    symbols: { calls: ["symbol-equipment"] },
    hexa: { calls: HEXA, optional: HEXA },
    // 유니온은 탭을 열거나 새로고침할 때 부르지 않고, 버튼을 눌러 받아 둔 것만 함께 보낸다.
    loadout: { calls: LOADOUT, optional: LOADOUT, extras: UNION },
    growth: { calls: ["basic", "days"], dated: [], needsKey: "성장은 날짜마다 넥슨을 불러야 해 내 API 키로만 받습니다. 키를 넣으면 이 캐릭터의 성장을 볼 수 있습니다." },
    history: { calls: ["basic", "records"], dated: [], needsKey: "기록은 날짜마다 넥슨을 불러야 해 내 API 키로만 받습니다. 키를 넣으면 이 캐릭터의 기록을 볼 수 있습니다." },
    expiration: { calls: EXPIRING, optional: EXPIRING, countsDays: true },
    scheduler: { calls: ["basic", "scheduler", "stat"], optional: ["stat"], extras: ["ability", "item-equipment"], dated: ["scheduler"] },
};
/** 닉네임으로 추가한 캐릭터의 일정 탭. 일정은 키를 발급받은 계정의 캐릭터만 와서 부르지 않고 보스컷만 본다. */
const BOSS_CUT = { calls: ["basic", "stat"], optional: ["stat"], extras: ["ability", "item-equipment"], loading: "보스컷을 불러오는 중", empty: "아직 불러온 정보가 없습니다" };
const pageOf = ({ isAdded }, page) => isAdded && page === "scheduler" ? BOSS_CUT : PAGES[page];
/** 날짜별 기록을 쓰는 탭의 모듈. 첫 화면을 늦추지 않게 처음 열 때 받는다. */
const MODULES = { growth: () => import("./growth.js"), history: () => import("./history.js") };
const STORED = ["days", "records"];
/** 받아 둔 채로 남길 캐릭터 수. 보고 있는 캐릭터도 센다. */
const MAX_SEEN = 5;
/** 잠깐 알리는 시간. */
const BRIEF = 5000;

const element = id => document.getElementById(id);
const screen = element("character");
/** 위의 탭(data-tab)과, 화면이 둘 이상인 탭의 고르는 줄. data-page 가 있는 것이 화면 하나다. */
const tabList = screen.querySelector(".bar [role=tablist]");
const tabs = [...tabList.children];
const rows = [...screen.querySelectorAll("[data-views]")];
const choices = [...tabs.filter(tab => tab.dataset.page), ...rows.flatMap(row => [...row.children])];
const choiceOf = page => choices.find(choice => choice.dataset.page === page);
const groupOf = page => choiceOf(page).dataset.tab ?? choiceOf(page).parentElement.dataset.views;
const refresh = element("refresh");
const notice = element("notice");
const dayBar = element("day-bar");
const guides = ["page-loading", "page-empty", "page-locked", "page-offline", "page-failed"].map(element);

/**
 * 보고 있는 캐릭터. 다른 캐릭터를 열면 새로 만든다.
 * responses 는 받은 응답 { body, time }, drawn 은 탭마다 그릴 때 쓴 응답이다. 같은 것인지로 견주므로 고치지 않고 새로 만들어 바꾼다.
 */
let view;
/** 받은 모듈. 이름은 탭의 것이고, day 는 이날 보기의 day.js 다. */
const loaded = {};
/** 앞서 본 캐릭터가 받아 둔 것과 떼어 낸 화면. ocid 로 찾고, 본 지 오래된 것이 앞이다. 이 창의 메모리에만 있다. */
const seen = new Map();
/** 다른 캐릭터로 옮겨 갈 때 받아 두었던 일정. ocid 로 찾는다. 주간 보스가 쓰므로 seen 에서 밀려나도 남긴다. */
const schedules = new Map();
/** 받아 두었던 유니온. ocid 로 찾는다. 저절로 다시 받지 않으므로 seen 에서 밀려나거나 이름과 레벨이 달라져도 남긴다. */
const unions = new Map();
/** HEXA 에서 고른 목표와 적은 조각 { goals, fragments }. ocid 로 찾는다. 다시 받을 수 없는 것이라 seen 에서 밀려나거나, 레벨이 달라지거나, 그리기 전에 떠나도 남긴다. */
const aims = new Map();
/** 닉네임으로 찾으면서 부른 스탯과 미리 그리는 화면 { stat, sentAt, drawing: { page, body, content } }. ocid 로 찾고, 열 때 한 번 쓴다. 목록에 놓이기 전의 것이라 keepOnly 는 버리지 않는다. */
const prepared = new Map();

/** 저절로 처음 보일 탭. 일정을 보다 열면 일정이다. */
const firstPage = () => view?.page === "scheduler" ? "scheduler" : "overview";

/** 찾은 캐릭터의 스탯을 부른다. 처음 보일 탭에 드는 것이라 기본 정보를 기다리지 않는다. 받아 둔 것이 있으면 부르지 않는다. */
export function askStat(ocid, signal, stopping) {
    if (responseOf("stat", ocid) || isRecent(prepared.get(ocid)?.sentAt)) return;
    const stat = fetchNexon(addressOf("stat", ocid), signal, { stopping });
    // 오류는 여는 쪽이 알린다. 열기 전에 나도 브라우저가 처리하지 않은 오류로 치지 않게 한다.
    stat.catch(() => {});
    prepared.set(ocid, { stat, sentAt: Date.now() });
}

/** 목록을 그리는 동안 처음 보일 탭도 그린다. 스탯을 받지 못했으면 열 때 그린다. */
export function drawAhead({ ocid, label }, basic, signal) {
    const ahead = prepared.get(ocid), page = firstPage();
    ahead?.stat.then(stat => {
        const body = bodyOf({ label, isAdded: true }, page, { basic, stat });
        ahead.drawing = { page, body, content: render(page, body, signal) };
        ahead.drawing.content.catch(() => ahead.drawing = undefined);
    }, () => {});
}

/** 찾기가 끝났는데 다른 화면으로 가 열지 않았으면, 받지 못한 스탯을 버려 나중에 열 때 다시 부른다. */
export const dropFailed = ocid => prepared.get(ocid)?.stat.catch(() => prepared.delete(ocid));

/** 앞서 본 캐릭터나 보던 캐릭터를 열면 받아 둔 화면을 그대로 보인다. 그사이 목록의 이름이나 레벨이 달라졌으면 버리고 새로 받는다. page 는 처음 보일 탭이고, 없으면 보던 탭이다. 처음 여는 캐릭터는 개요다. 일정을 보다 열면 앞서 본 캐릭터도 일정이다. isToBosses 면 일정을 보스가 보이는 자리로 연다. day 가 있으면 개요와 장비는 그날의 것을 보인다. received 는 주간 보스와 허수딜 기록, 비교, 닉네임으로 찾기, 카드의 그림 채우기에서 받은 응답이고, 더 새것이면 쓴다. 기본 정보는 목록의 이름과 레벨에도 맞아야 한다. onDummy 는 도움말에서 허수딜 적기를 눌렀을 때 부른다. onPage 는 보이는 탭과 그 날짜를, onBasic 은 새로 받은 이름과 레벨을, onLook 은 캐릭터 그림을, onRejectedKey 는 키가 거절된 까닭을 받는다. onReceived 는 받기가 끝날 때마다 부른다. */
export function open({ ocid, label, name, level, isAdded }, { page, day, isToBosses, received, onPage, onBasic, onReceived, onDummy, onRejectedKey }) {
    if (view?.ocid !== ocid || !matches(view, name, level)) {
        const first = firstPage();
        leave();
        const last = seen.get(ocid);
        const { panels = {}, ...kept } = last && matches(last, name, level) ? last : { page: first, responses: { ...unions.get(ocid) }, drawn: {}, nextEnds: {}, picks: { ...aims.get(ocid) }, urgent: 0, scrolled: {}, lastOf: {} };
        seen.delete(ocid);
        if (seen.size === MAX_SEEN) seen.delete(seen.keys().next().value);
        view = {
            ...kept,
            page: first === "scheduler" ? first : kept.page,
            ocid,
            closing: new AbortController(),
            fetching: new Set(),
            importing: new Set(),
            redrawing: {},
            turn: Promise.resolve(),
            error: undefined,
            brief: undefined,
        };
        // 배너의 자리는 다시 붙은 것을 banner.js 의 ResizeObserver 가 보고 정한다.
        for (const [name, content] of Object.entries(panels)) panel(name).append(content);
    }
    // 키를 넣거나 지우면 같은 캐릭터라도 이름표가 바뀐다.
    Object.assign(view, { label, onPage, onBasic, onReceived, onDummy, onRejectedKey });
    const { basic } = view.responses;
    for (const [response, given] of received.flatMap(Object.entries)) {
        // 그림을 채운 뒤 목록을 다시 불러와 레벨이 올랐으면 채우면서 받은 것은 옛것이다.
        if (isNewer(given, view.responses[response]) && (response !== "basic" || matches({ responses: { basic: given } }, name, level))) view.responses = { ...view.responses, [response]: given };
    }
    view.ahead = prepared.get(ocid) ?? view.ahead;
    prepared.delete(ocid);
    view.day = day;
    view.isAdded = isAdded;
    select(page in PAGES ? page : view.page);
    focusTab();
    if (isToBosses) view.toBoss = {};
    goToBosses();
    // 비교에서 기본 정보만 새로 받았으면 이미 그린 탭의 경험치도 맞춘다. 기본 정보로 다시 그리는 탭이면 그때 맞는다.
    if (basic && basic !== view.responses.basic && view.drawn.overview && (view.page === "skills" || !PAGES[view.page].calls.includes("basic"))) redrawBehind(view, "overview");
}

/** 개요나 주간 보스에서 열었으면 일정이 보이는 대로 한 번 그 보스(toBoss 의 title)나 보스의 제목으로 내린다. 그 전에 다른 탭으로 옮겨 가면 그만둔다. */
function goToBosses() {
    if (!view.toBoss || !(view.page in view.drawn)) return;
    seek(view.toBoss.title);
    view.toBoss = undefined;
    view.refilter?.();
    landOnBosses();
}

/** 기록의 안내에서 열었으면 추이가 지금의 기록으로 그려지는 대로 한 번 채울 기간을 고른다. */
function goToUnfilled() {
    const { isToUnfilled, page, drawn, responses } = view;
    if (!isToUnfilled || page !== "growth" || !drawn.growth || drawn.growth.days !== responses.days) return;
    view.isToUnfilled = false;
    loaded.growth.showUnfilled(panel(page).firstElementChild);
    update();
}

/** 내린 자리를 적어 둔다. 새 일정이 와도 그사이 굴렸으면 다시 내리지 않는다. */
function landOnBosses() {
    showBosses(panel(view.page), true);
    view.landed = spotOf(view.page);
}

/** 그 탭을 굴려 둔 자리. 휴대폰 폭에서는 칸 대신 문서를 민다. */
const spotOf = page => [document.scrollingElement, ...scrolls(page)].map(box => box.scrollTop).join();

const focusTab = () => tabs.find(tab => tab.dataset.tab === groupOf(view.page)).focus({ preventScroll: true });

/** 받아 둔 기본 정보가 목록과 같은가. 아직 받지 않았으면 다를 것이 없다. */
function matches({ responses: { basic } }, name, level) {
    if (!basic) return true;
    const { character_name, character_level } = JSON.parse(basic.body);
    return character_name === name && character_level === level;
}

/** 키 창이 닫혔을 때. 키가 있고 없음에 따라 다른 안내를 맞춘다. */
export const matchKey = () => view && update();

/** 보던 것과 남겨 둔 것을 모두 버리고 기록 채우기도 멈춘다. */
export function close() {
    (loaded.growth ?? loaded.history)?.forget();
    drop();
    for (const kept of [seen, schedules, unions, aims, prepared]) kept.clear();
}

/** 같은 캐릭터의 ocid 가 바뀌었을 때. 받아 둔 것을 그대로 쓴다. */
export function rename(from, to) {
    for (const kept of [seen, schedules, unions, aims, prepared]) {
        if (kept.has(from)) kept.set(to, kept.get(from));
        kept.delete(from);
    }
    if (view?.ocid === from) view.ocid = to;
}

/** 목록에서 사라진 캐릭터를 버린다. */
export function keepOnly(ocids) {
    for (const kept of [seen, schedules, unions, aims]) {
        for (const ocid of kept.keys()) {
            if (!ocids.includes(ocid)) kept.delete(ocid);
        }
    }
    if (view && !ocids.includes(view.ocid)) drop();
}

/** 보던 캐릭터가 남아 있는가. 불러온 목록에 그 ocid 가 없으면 keepOnly 가 버린다. */
export const isOpen = () => Boolean(view);

/** 일정 탭에서 받아 둔 일정 { body, time }. 받지 않았으면 없다. */
export const scheduleOf = ocid => (view?.ocid === ocid ? view.responses.scheduler : undefined) ?? schedules.get(ocid);

/** 일정 탭이 그 캐릭터의 일정을 받는 중인가. 받은 일정은 그 탭을 그린 뒤에야 scheduleOf 에 나온다. */
export const isReceivingSchedule = ocid => view?.ocid === ocid && isAskingSchedule(view);
/** 개요의 나머지 받기에는 오늘 받은 것이 없을 때만 일정이 든다. */
const isAskingSchedule = ({ fetching, responses }) => fetching.has("scheduler") || fetching.has("rest") && !(responses.scheduler && isToday(responses.scheduler.time));

/** 받아 둔 응답 { body, time }. 받지 않았으면 없다. */
export const responseOf = (name, ocid) => (view?.ocid === ocid ? view : seen.get(ocid))?.responses[name];

/** 다른 캐릭터로 옮겨 간다. 하나라도 그렸으면 화면을 떼어 남겨 둔다. */
function leave() {
    if (!view) return;
    const { ocid, page, responses, drawn, nextEnds, picks, skills, refilter, urgent, scrolled, lastOf } = view;
    if (responses.scheduler) schedules.set(ocid, responses.scheduler);
    unions.set(ocid, Object.fromEntries(Object.entries(responses).filter(([name]) => isUnion(name))));
    aims.set(ocid, { goals: picks.goals, fragments: picks.fragments });
    // 우리가 끊은 일정은 불러 본 것으로 치지 않는다. 그러지 않으면 돌아와도 15분 동안 옛 일정이 남는다.
    const scheduleTriedAt = isAskingSchedule(view) ? undefined : view.scheduleTriedAt;
    if (Object.keys(drawn).length > 0) {
        const panels = {};
        for (const name of Object.keys(PAGES)) {
            panels[name] = new DocumentFragment();
            panels[name].append(...panel(name).childNodes);
        }
        seen.set(ocid, { page, responses, drawn, nextEnds, picks, skills, refilter, scheduleTriedAt, urgent, scrolled, lastOf, panels });
    }
    drop();
}

/** 받던 것을 끊고 화면을 비운다. */
function drop() {
    view?.closing.abort();
    view = undefined;
    loaded.day?.forget();
    for (const page of Object.keys(PAGES)) panel(page).replaceChildren();
}

const panel = page => element(`panel-${page}`);
const scrolls = page => [...panel(page).querySelectorAll(".scroll")];

/** 받아 둔 화면이 있으면 보던 자리까지 그대로 보이고, 빠졌거나 그사이 달라진 것만 받는다. */
function select(page) {
    view.page = page;
    view.lastOf[groupOf(page)] = page;
    view.onPage(page, view.day);
    view.error = view.brief = undefined;
    view.isToUnfilled = false;
    view.toBoss = undefined;
    stopSeeking();
    // 거르기와 물약은 함께 쓴다. 그사이 다른 캐릭터에서 바꿨을 수 있다.
    if (page === "scheduler") view.refilter?.();
    // 지난 하루의 장비에서 바꿨을 수 있다.
    const gear = page === "equipment" && panel(page).querySelector(".gear");
    if (gear) showGear(gear, view.picks);
    if (isPast(view)) fetchDay();
    else if (isBehind(view, page)) fetchPage(page);
    else fetchGear(view, page);
    if (page === "overview" && !isPast(view)) {
        view.error ??= restErrorOf(view);
        view.restError = undefined;
    }
    update();
    const at = isPast(view) ? undefined : view.scrolled[page];
    window.scrollTo(0, at?.top ?? 0);
    if (at) for (const [index, box] of scrolls(page).entries()) box.scrollTop = at.boxes[index];
}

// 화면을 떼거나 숨기면 자리를 잃어 밀 때마다 적어 둔다. 칸의 scroll 은 위로 퍼지지 않아 내려올 때 듣는다. 휴대폰 폭에서는 칸 대신 문서를 민다.
document.addEventListener("scroll", () => {
    if (view && !screen.hidden && !isPast(view)) view.scrolled[view.page] = { top: window.scrollY, boxes: scrolls(view.page).map(box => box.scrollTop) };
}, { capture: true, passive: true });

/** 최신 값 대신 지난 하루를 보이는 중인가. 다른 탭은 날짜를 골라 두었어도 늘 최신 값이다. */
const isPast = ({ day, page }) => Boolean(day) && "past" in PAGES[page];

/** 그날의 개요를 연다. 이미 지난 하루를 보고 있으면 탭은 그대로다. 날짜가 비면 최신 값으로 돌아간다. */
function openDay(day) {
    const page = isPast(view) ? view.page : "overview";
    view.day = day || undefined;
    select(page);
}

/** 데스크톱의 GameDateText.LongText. Intl 의 한국어 요일은 브라우저마다 모양이 다르다. */
function longText(date) {
    const day = new Date(date);
    return `${day.getUTCFullYear()}년 ${day.getUTCMonth() + 1}월 ${day.getUTCDate()}일 (${"일월화수목금토"[day.getUTCDay()]})`;
}

/** 지난 하루는 day.js 가 따로 받아 그린다. 최신 값의 응답, 화면, 받는 차례와 섞지 않는다. 날짜 줄은 day.js 를 받지 못해도 최신 값으로 돌아갈 수 있게 여기서 보인다. */
async function fetchDay() {
    const mine = view, { day, page } = view;
    dayBar.querySelector("span").textContent = `${longText(day)} 기록`;
    const past = mine.past = { isFetching: true, isDrawn: false };
    const isShown = () => mine === view && past === mine.past;
    try {
        loaded.day ??= await import("./day.js").catch(error => {
            throw notLoaded(error);
        });
        if (!isShown()) return;
        await loaded.day.showDay(mine.ocid, day, page, PAGES[page].past, mine.picks);
        past.isDrawn = true;
    } catch (error) {
        // 다른 탭으로 옮겨 갔으면 알리지 않는다. 돌아오면 다시 받는다.
        if (!isShown() || !isPast(mine)) return;
        if (error.isKeyRejected) mine.onRejectedKey(error.message);
        else mine.error = error;
    } finally {
        past.isFetching = false;
        if (isShown()) update();
    }
}

const latestRecorded = (time = new Date()) => recentDays(1, time.getTime())[0];

/**
 * 지금 넥슨에서 받을 응답의 이름. isRefresh 는 새로고침이나 유니온 받기를 누른 것, isReturning 은 일정을 보던 창으로 돌아온 것이고, 둘 다 아니면 탭을 연 것이다. calls 는 탭이 받는 것 말고 다른 것을 받을 때 넘긴다.
 * 새로고침해도 받은 지 얼마 안 된 것(isRecent)은 다시 부르지 않는다. 일정은 날이 바뀌었으면 부르고, 날짜별 기록은 조회할 수 있는 날이 늘었으면 다시 읽는다.
 */
function wantedOf(mine, page, { isRefresh = false, isReturning = false, calls = pageOf(mine, page).calls } = {}) {
    const { responses, scheduleTriedAt } = mine;
    const times = Object.fromEntries(Object.entries(responses).map(([name, { time }]) => [name, time]));
    const lacksDays = name => STORED.includes(name) && latestRecorded(times[name]) !== latestRecorded();
    const names = isRefresh ? calls.filter(name => !isRecent(times[name]) || name === "scheduler" && !isToday(times[name]) || lacksDays(name))
        : calls.includes("scheduler") ? dueResponses(times, scheduleTriedAt, new Date(), { isOpening: !isReturning })
        : calls.filter(name => !(name in responses) || lacksDays(name));
    // 배너와 경험치 바에 쓰여 어느 탭이든 있어야 한다. 창으로 돌아온 것만으로 거듭 부르지는 않는다.
    const needsBasic = !("basic" in responses) && (names.length > 0 || !isReturning);
    return [...new Set(needsBasic ? ["basic", ...names] : names)];
}

/** 조각에 보내는 응답. 개요에는 오늘 받은 일정만 보낸다. 지난 것으로는 남은 횟수를 말할 수 없다. 허수딜 기록은 응답이 아니지만, 바뀌면 개요를 다시 그리게 글자로 함께 둔다. */
function inputsOf(mine, page, responses) {
    const { calls, extras = [], countsDays } = pageOf(mine, page);
    const has = name => name in responses && (name !== "scheduler" || page !== "overview" || isToday(responses.scheduler.time));
    const inputs = Object.fromEntries(["basic", ...calls, ...extras].filter(has).map(name => [name, responses[name]]));
    // 남은 날은 서버가 그린 날에 센 것이다. 그날을 함께 적어 두어, 날이 바뀌면 달라진 것으로 친다.
    if (countsDays && EXPIRING.some(name => name in inputs)) inputs.today = koreanDay(new Date());
    // 키를 넣으면 추가한 캐릭터가 계정의 것이 될 수 있다.
    if (mine.isAdded && ["overview", "scheduler"].includes(page)) inputs.isAdded = true;
    // 다음 목표 보스도 보스컷처럼 켠 물약으로 셈한다.
    if (page === "overview" && has("stat")) inputs.potions = JSON.stringify(readPotions());
    const dummy = page === "overview" && dummyOf(mine.label);
    if (dummy) inputs.dummy = JSON.stringify({ ...dummy, potions: readPotions() });
    return inputs;
}

/** 그린 뒤에 만료 시각이 지났는가. 벌써 다시 그리고 있으면 아니다. */
const hasEnded = (mine, page) => !(page in mine.redrawing) && mine.nextEnds[page] <= Date.now();

/** 그린 뒤에 그 탭이 쓰는 응답이 달라졌거나 만료 시각이 지났는가. 기본 정보만 바뀐 탭은 matchBasic 이 맞춘다. */
function isChanged(mine, page, responses) {
    const { calls, extras = [] } = pageOf(mine, page);
    const [inputs, before] = [inputsOf(mine, page, responses), mine.redrawing[page] ?? mine.drawn[page]];
    return hasEnded(mine, page) || [...calls, ...extras, "today", "isAdded", "potions", "dummy"].some(name => inputs[name] !== before?.[name]);
}

/** 내 키가 있어야 받는 탭을 키 없이 보고 있는가. 받지 않고 안내만 보인다. */
const isLocked = page => Boolean(PAGES[page].needsKey) && callRoute() === "lookup";

/** 넥슨에서 받을 것이 있거나, 다른 탭에서 새로 받았거나, 받아 두고 그리지 못했다. */
const isBehind = (mine, page, how) => page === "skills"
    ? !mine.skills?.isComplete()
    : wantedOf(mine, page, how).length > 0 || isChanged(mine, page, mine.responses);

/** 개요를 보고 있으면 장비를 뒤이어 받는다. 개요를 먼저 보이고, 장비가 오면 점검, 요약, 배지를 채운다. 키가 없으면 여럿이 나눠 쓰는 몫이라 장비 탭을 열 때만 받는다. */
function fetchGear(mine, page, { isRefresh = false, calls } = {}) {
    if (page !== "overview" || calls || isPast(mine) || !(page in mine.drawn) || callRoute() !== "own") return;
    const has = mine.responses[GEAR[0]];
    if (isRefresh ? isRecent(has?.time) : has) return;
    fetchPage(page, { isRefresh, calls: GEAR });
}

/** 점검이 받지 않은 것으로 적은 응답의 이름과 점검에 적는 이름. */
const missing = () => JSON.parse(element("fetch-rest")?.dataset.rest ?? "{}");

/** 받았지만 서버가 풀지 못해 점검이 받지 않은 것으로 적은 응답의 이름. */
const unreadOf = ({ responses, drawn }) => Object.keys(missing()).filter(name => name in responses && responses[name] === drawn.overview[name]);

/** 점검에서 빠진 자료 가운데 이번에도 받지 못한 것의 이름과 까닭을 적은 오류. rest 는 응답의 이름과 점검에 적는 이름, failures 는 응답마다의 오류다. 멈춰서 부르지 않은 것은 멈춘 까닭을 적는다. 글은 Core 의 DiagnosticItem.FailureText 와 같다. */
function restFailure(mine, { rest, failures }, error) {
    const received = inputsOf(mine, "overview", mine.responses);
    const stopped = Object.values(failures).find(failure => !failure.isLimited);
    const names = {};
    for (const name of Object.keys(rest)) if (failures[name] || !(name in received)) (names[messageOf(failures[name]?.isLimited ? failures[name] : stopped ?? error)] ??= []).push(rest[name]);
    const groups = Object.entries(names).map(([reason, group]) => [group.join(", "), reason]);
    // 다 받고 그리지만 못했다.
    if (groups.length === 0) return error;
    return new Failure(groups.length === 1 ? `받지 못한 자료: ${groups[0].join(". ")}` : `받지 못한 자료가 있습니다. ${groups.map(group => group.join(": ")).join(" ")}`, stopped ?? error);
}

/** 다른 탭을 보는 사이에 나머지 받기가 받지 못한 것. 그 뒤에 그 탭에서 받은 것은 뺀다. */
function restErrorOf(mine) {
    if (!mine.restError) return undefined;
    const { rest, failures, error } = mine.restError, left = Object.fromEntries(Object.entries(rest).filter(([name]) => name in missing()));
    return Object.keys(left).length > 0 ? restFailure(mine, { rest: left, failures }, error) : undefined;
}

/** 앞의 받기가 끝나기를 기다렸다가 받는다. 스킬은 껍데기까지만 차례를 쓴다. 다른 캐릭터로 옮겨 갔으면 늦게 온 것을 버린다. how 는 wantedOf 에 넘긴다. 유니온은 세팅 탭의 것과 따로 센다. */
function fetchPage(page, how = {}) {
    // 내 키가 있어야 받는 탭은 키 없이 부르지 않는다. 날짜를 붙인 호출이 거절되면 없는 날로 저장된다.
    if (isLocked(page)) return;
    const mine = view;
    if (page in MODULES && !(page in loaded)) {
        loadModule(mine, page, how);
        return;
    }
    const work = how.calls === UNION ? "union" : how.calls === GEAR ? "gear" : how.rest ? "rest" : page;
    if (mine.fetching.has(work)) return;
    mine.fetching.add(work);
    mine.error = mine.brief = undefined;
    mine.turn = mine.turn.then(() => new Promise(async release => {
        try {
            // 저절로 받을 때는, 차례가 왔을 때 다른 탭을 보고 있으면 부르지 않는다.
            if (mine !== view || !how.isRefresh && mine.page !== page) return;
            await (page === "skills" ? receiveSkills(mine, page, how, release) : receive(mine, page, how));
        } catch (error) {
            if (mine !== view) return;
            if (error.isKeyRejected) {
                mine.onRejectedKey(error.message);
                return;
            }
            // 다른 탭으로 옮겨 갔으면 알리지 않는다. 돌아오면 다시 받는다.
            // 나머지 받기는 돌아와도 저절로 다시 받지 않아, 까닭을 그때 알린다. 지난 하루의 개요에는 점검이 없다.
            if (how.rest && (mine.page !== page || isPast(mine))) mine.restError = { rest: how.rest, failures: how.failures, error };
            else if (mine.page === page) mine.error = how.rest ? restFailure(mine, how, error) : error;
        } finally {
            mine.fetching.delete(work);
            if (mine === view) {
                if (!mine.error && mine.page === page) fetchGear(mine, page, how);
                update();
                goToBosses();
                goToUnfilled();
                mine.onReceived();
            }
            release();
        }
    }));
}

/** 받은 것까지 그린 뒤에 오류를 던진다. */
async function receive(mine, page, how) {
    const { calls, optional = [], extras = [] } = pageOf(mine, page);
    const wanted = wantedOf(mine, page, how);
    if (how.isRefresh && wanted.length === 0) tellNothingNew(mine, page);
    // 저절로 다시 받은 일정이 비어 와도 오늘 받아 보이던 것은 지우지 않는다.
    const keepsSchedule = page === "scheduler" && !how.isRefresh && isToday(mine.responses.scheduler?.time);
    if (wanted.includes("scheduler")) mine.scheduleTriedAt = new Date();
    // 찾으면서 부른 것은 한 번만, 부른 지 얼마 안 됐을 때만 쓴다.
    const needsStat = wanted.includes("stat"), ahead = needsStat && isRecent(mine.ahead?.sentAt) ? mine.ahead : undefined;
    if (needsStat) mine.ahead = undefined;
    const { received, failure } = await receiveEach(wanted, async (name, stopping) => {
        if (STORED.includes(name)) return { body: await loaded[page].read(mine.ocid), time: new Date() };
        const { body, time } = await (name === "stat" && ahead ? ahead.stat : fetchNexon(addressOf(name, mine.ocid), mine.closing.signal, { stopping })).catch(error => {
            if (how.failures) how.failures[name] = error;
            throw error;
        });
        return { body: isUnion(name) ? trim(name, body) : body, time };
    });
    if (mine !== view) return;
    // 키가 거절됐으면 그리지 않고 키 화면으로 간다.
    if (failure?.isKeyRejected) throw failure;

    const responses = { ...mine.responses, ...received };
    const has = name => name in responses;
    const canDraw = has("basic") && [...calls, ...extras].some(has) && calls.every(name => has(name) || optional.includes(name));
    if (canDraw && isChanged(mine, page, responses)) await redraw(mine, page, responses, keepsSchedule, ahead?.drawing);
    else mine.responses = responses;
    const unread = how.rest && mine === view ? unreadOf(mine) : [];
    for (const name of unread) how.failures[name] = unreadable();
    if (failure || unread.length > 0) throw failure ?? unreadable();
}

/** 스킬은 응답이 열둘이라 껍데기를 먼저 붙이고 온 묶음부터 보인다. 무엇을 다시 받을지는 skills.js 가 고른다. 받은 묶음은 skills.js 에만 두어 다른 탭의 받기와 섞이지 않으므로, 껍데기를 붙이면 차례를 넘기고(release) 끝까지 받는다. */
async function receiveSkills(mine, page, { isRefresh }, release) {
    if (!mine.skills) {
        await receive(mine, page, {});
        if (mine !== view) return;
        mine.skills = openSkills(panel(page).firstElementChild);
        update();
    }
    release();
    const { signal } = mine.closing;
    const hasCalled = await mine.skills.receive(
        (name, stopping) => callNexon(addressOf(name, mine.ocid), signal, { stopping, isYielding: true }),
        answers => render("skill-groups", `{${Object.entries(answers).map(([name, body]) => `"${name}":${body}`)}}`, signal),
        () => {
            if (mine === view) update();
        });
    if (isRefresh && !hasCalled) tellNothingNew(mine, page);
}

/** 모듈을 받은 뒤에 그 탭을 받는다. 차례(turn)와 fetching 에 넣지 않아, 모듈이 늦어도 다른 탭을 받고 새로고침할 수 있다. */
async function loadModule(mine, page, how) {
    if (mine.importing.has(page)) return;
    mine.importing.add(page);
    mine.error = mine.brief = undefined;
    try {
        loaded[page] = await MODULES[page]();
    } catch (error) {
        // 다른 탭으로 옮겨 갔으면 알리지 않는다. 돌아오면 다시 받는다.
        if (mine.page === page) mine.error = notLoaded(error);
    }
    mine.importing.delete(page);
    if (mine !== view) return;
    if (page in loaded && mine.page === page) fetchPage(page, how);
    update();
}

/** 그 캐릭터의 날짜별 기록을 버려 다시 읽게 한다. */
function dropDays(ocid, names = STORED) {
    const mine = view?.ocid === ocid ? view : seen.get(ocid);
    if (mine) mine.responses = Object.fromEntries(Object.entries(mine.responses).filter(([name]) => !names.includes(name)));
}

const growthHandlers = {
    /** 채우는 동안 기록이나 성장을 열면 그때까지 받은 날을 보인다. */
    onProgress: ocid => {
        // 성장도 다른 데 다녀오면 다시 읽는다. 보고 있는 동안에는 막대만 바꾼다.
        dropDays(ocid, view?.ocid === ocid && view.page === "growth" ? ["records"] : STORED);
        if (view?.page === "growth") update();
    },
    /** 막대와 멈추기는 바로 숨기고, 다시 그리는 것은 받던 탭이 끝난 뒤에 한다. 그 캐릭터를 보고 있지 않으면 다음에 열 때 그린다. */
    onEnd: ocid => {
        dropDays(ocid);
        loaded.day?.forgetDates();
        if (view?.page === "growth") update();
        (view?.turn ?? Promise.resolve()).then(() => {
            // 받던 탭이 그리면서 옛 기록을 되돌려 놓았을 수 있다.
            dropDays(ocid);
            if (!(view?.page in MODULES)) return;
            if (isBehind(view, view.page)) fetchPage(view.page);
            update();
        });
    },
};

export function addressOf(name, ocid) {
    const query = new URLSearchParams({ ocid });
    if (name === "scheduler") return `scheduler/character-state?${query}`;
    if (isUnion(name)) return `user/${name}?${query}`;
    if (!name.startsWith("skill-")) return `character/${name}?${query}`;
    query.set("character_skill_grade", name.slice("skill-".length));
    return `character/skill?${query}`;
}

/** 서버가 풀지 못한 것은 앞서 받은 값으로 되돌려 다시 그린다. */
async function redraw(mine, page, responses, keepsSchedule, drawing) {
    let content;
    try {
        content = await draw(mine, page, responses, drawing);
    } catch (error) {
        // 우리 서버가 끊긴 것이면 두어, 다시 열 때 넥슨을 또 부르지 않는다.
        if (!error.isLimited) mine.responses = responses;
        throw error;
    }
    const broken = content.dataset.unreadable?.split(" ") ?? [];
    if (broken.length > 0) {
        const kept = broken.filter(name => name in mine.responses && mine.responses[name] !== responses[name]);
        for (const name of broken) delete responses[name];
        for (const name of kept) responses[name] = mine.responses[name];
        if (kept.length > 0) content = await draw(mine, page, responses);
    }
    if (mine !== view) return;
    // 비어 와도 보스컷은 그린다.
    const hasSchedule = part => part?.querySelector(".schedule") && !("empty" in part.dataset);
    if (keepsSchedule && hasSchedule(panel(page).firstElementChild) && !hasSchedule(content)) return;
    // 앞서 받은 기본 정보는 이미 맞췄다. 다시 알리면 그 뒤에 불러온 목록의 새 레벨을 되돌린다.
    const isNewBasic = Object.values(mine.drawn).every(({ basic }) => basic !== responses.basic);
    mine.responses = responses;
    place(mine, page, content, inputsOf(mine, page, responses));
    if (isNewBasic) matchBasic(mine, page);
    delete mine.redrawing[page];
    if (page !== "overview" && mine.drawn.overview && isChanged(mine, "overview", responses)) redrawBehind(mine, "overview");
    if (broken.length > 0) throw unreadable();
}

/** 조각을 받는다. 미리 그린 것(drawing)이 보낼 것과 같은 것으로 그린 것이면 그것을 쓴다. */
async function draw(mine, page, responses, drawing) {
    const body = bodyOf(mine, page, responses);
    return (await (drawing?.page === page && drawing.body === body ? drawing.content : render(page, body, mine.closing.signal))).querySelector("[data-page]");
}

/** 넥슨이 준 원문을 그대로 이어 보낸다. 날짜별 기록은 records.js 가 줄여 둔 것이다. */
function bodyOf(mine, page, responses) {
    const { today, isAdded, potions, dummy, ...inputs } = inputsOf(mine, page, responses);
    const parts = Object.entries(inputs).map(([name, { body }]) => `"${name}":${body}`);
    // 보스컷에 스탯을 언제 받았는지 적고, 켠 물약으로 셈한다.
    if (page === "scheduler" && "stat" in responses) parts.push(`"stat-fetched-at":"${responses.stat.time.toISOString()}"`, `"potions":${JSON.stringify(readPotions())}`);
    if (potions) parts.push(`"potions":${potions}`);
    if (isAdded) parts.push(`"is-added":true`);
    if (dummy) parts.push(`"dummy":${dummy}`);
    const union = Object.keys(inputs).filter(isUnion);
    if (union.length > 0) parts.push(`"union-fetched-at":${JSON.stringify(Object.fromEntries(union.map(name => [name, inputs[name].time])))}`);
    return `{${parts}}`;
}

/** 받아 둔 것으로 뒤에서 다시 그린다. 개요의 점검과 요약은 다른 탭에서 받은 자료로도, 남은 날과 배지는 날이 바뀌어도 달라진다. 차례(turn)에 세우지 않아 다음 탭의 받기를 늦추지 않는다. */
async function redrawBehind(mine, page) {
    // 그사이 더 새 자료로 그린 것이 있으면 버린다.
    const { responses, redrawing } = mine;
    const inputs = redrawing[page] = inputsOf(mine, page, responses);
    try {
        const content = await draw(mine, page, responses);
        if (mine !== view || redrawing[page] !== inputs) return;
        const isNewBasic = Object.values(mine.drawn).every(({ basic }) => basic !== inputs.basic);
        place(mine, page, content, inputs);
        if (isNewBasic) matchOthers(mine, page);
        update();
    } catch {
        // 있던 화면을 둔다. 그 탭을 열면 다시 그린다.
    } finally {
        if (redrawing[page] === inputs) delete redrawing[page];
    }
}

/** 그린 것을 놓는다. 개요에 점검과 요약의 자료만 더 온 것이면 그 자리만 바꾼다. 통째로 바꾸면 열어 둔 도움말이 닫히고 그림을 다시 받는다. 허수딜 기록이 있으면 장비가 DPS 도 바꾼다. */
function place(mine, page, content, inputs) {
    const before = mine.drawn[page], [old, fresh] = [panel(page), content].map(part => part.querySelector(".diagnostics"));
    mine.drawn[page] = inputs;
    // 배포 전부터 열려 있던 창에서는 눌러도 되지 않아 숨겨 보낸다.
    const rest = content.querySelector("#fetch-rest");
    if (rest) rest.hidden = false;
    // 더 끝날 것이 없으면 NaN 이라 어느 때와 견주어도 지나지 않은 것이 된다.
    mine.nextEnds[page] = Date.now() + Number(content.dataset.endsIn);
    if (!old || !fresh || inputs.dummy || ["basic", "stat", "dummy"].some(name => before?.[name] !== inputs[name])) {
        show(content);
        return;
    }
    const isPressed = old.contains(document.activeElement);
    old.replaceWith(fresh);
    if (isPressed) focusRest();
    // 목표는 장비의 공격력%와 켠 물약에 따라 달라진다.
    panel(page).querySelector(".next-boss").replaceWith(content.querySelector(".next-boss"));
    panel(page).querySelector("[data-summary]").dataset.summary = content.querySelector("[data-summary]").dataset.summary;
    if ("urgent" in content.dataset) mine.urgent = Number(content.dataset.urgent);
}

/** 나머지 받기를 눌러 둔 초점. 다 받아 버튼이 없어졌으면 탭으로 옮긴다. */
function focusRest() {
    const button = element("fetch-rest");
    if (button?.checkVisibility()) button.focus({ preventScroll: true });
    else focusTab();
}

/** 개요의 다음 목표 보스에서 보러 온 보스의 칸. */
const SOUGHT = ".boss.sought .tip";

function show(content) {
    const { page } = content.dataset;
    const gear = content.querySelector(".gear");
    if (gear) watchGear(gear, view.picks);
    if (page === "expiration") watchKinds(content, view.picks);
    if (page === "symbols") watchSymbols(content, view.picks, () => view.label);
    if (page === "hexa") watchCores(content, view.picks);
    if (page === "loadout") watchHyper(content, view.picks);
    const schedule = content.querySelector(".schedule");
    if (schedule) {
        // 화면에 보이는 것을 그린 응답으로 셈해야 보스의 차례가 같다. 다른 캐릭터에 다녀오면 view 가 새것이라, 누를 때의 것을 쓴다.
        view.refilter = watchSchedule(schedule, panel(page).querySelector(".schedule"), () => draw(view, page, view.drawn[page]));
        // 일정을 열 때 받는다. 받지 못해도 이름의 첫 글자가 남아 알리지 않는다.
        import("./faces.js").then(({ watchFaces }) => watchFaces(schedule), () => {});
    }
    if (page in MODULES) {
        const watch = page === "growth" ? loaded.growth.watchGrowth : loaded.history.watchHistory;
        watch(content, panel(page).firstElementChild, { ocid: view.ocid, basic: view.responses.basic.body, onRejectedKey: view.onRejectedKey, ...growthHandlers });
        loaded.day?.forgetDates();
    }
    // 장비 조각에는 없다. 장비만 센 수로 줄어들지 않게 한다.
    if ("urgent" in content.dataset) view.urgent = Number(content.dataset.urgent);
    const scroll = panel(page).querySelector(".scroll"), scrolled = scroll?.scrollTop;
    // 받는 동안 키보드로 읽던 곳이나 누른 버튼, 고르던 칸에 초점을 남긴다.
    const { goal, core, hyper, daily } = document.activeElement.dataset;
    const top = document.activeElement.getBoundingClientRect().top;
    const isPressed = document.activeElement.id === "fetch-rest";
    const focused = ["#fetch-union", ".scroll", ".bosses h3", SOUGHT, ".owned-fragments input", `[data-goal="${goal}"]`, `[data-core="${CSS.escape(core)}"]`, `[data-hyper="${hyper}"]`, `[data-daily="${daily}"]`].find(selector => panel(page).querySelector(selector) === document.activeElement);
    // 목표 보스가 없어 보스의 제목으로 갔는데 새로 받은 일정에는 있거나, 있던 것이 새로 받은 일정에는 없다.
    const isFound = focused === ".bosses h3" && !panel(page).querySelector(SOUGHT) && content.querySelector(SOUGHT), isGone = focused === SOUGHT && !content.querySelector(SOUGHT);
    const isLanded = view.landed === spotOf(page);
    panel(page).replaceChildren(content);
    if (focused) panel(page).querySelector(isGone ? ".bosses h3" : focused)?.focus({ preventScroll: true });
    if (isPressed && page === "overview") focusRest();
    if (scrolled) panel(page).querySelector(".scroll")?.scrollTo(0, scrolled);
    // 새 일정은 위의 묶음이 길어지거나 줄어 목표 보스가 밀린다. 휴대폰 폭에서는 칸 대신 문서를 민다.
    const moved = focused === SOUGHT ? document.activeElement.getBoundingClientRect().top - top : 0;
    if (moved && document.activeElement.matches(SOUGHT)) for (const box of [panel(page).querySelector(".scroll"), document.scrollingElement]) box.scrollTop += moved;
    if ((isFound || isGone) && isLanded) landOnBosses();
    watchBanner(content.querySelector(".banner"));
}

/** 새로 받은 이름과 레벨을 카드, 사이드바, 이미 그린 다른 탭에 맞춘다. */
function matchBasic(mine, page) {
    mine.onBasic(JSON.parse(mine.responses.basic.body));
    matchOthers(mine, page);
}

/** 이미 그린 다른 탭의 이름, 길드, 경험치를 맞춘다. 그 탭들을 다시 그리지 않아 고른 것이 그대로 남는다. */
function matchOthers(mine, page) {
    for (const other of Object.keys(mine.drawn).filter(other => other !== page)) {
        for (const part of ["h2", ".affiliation-text", ".experience"]) {
            panel(other).querySelector(part).replaceWith(panel(page).querySelector(part).cloneNode(true));
        }
    }
}

/** 새로고침했는데 부를 것이 없었다. 잠깐 뒤 지운다. */
function tellNothingNew(mine, page) {
    if (mine.page !== page) return;
    const brief = mine.brief = { text: `받은 지 ${updateMinutes()}분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다.` };
    setTimeout(() => {
        if (mine !== view || mine.brief !== brief) return;
        mine.brief = undefined;
        update();
    }, BRIEF);
}

/** 그 탭에 보이는 것 가운데 가장 오래된 것을 받은 시각. */
function fetchedAt(mine, page) {
    const { drawn, skills } = mine;
    if (page === "skills") return skills?.fetchedAt();
    const { calls, dated = calls } = pageOf(mine, page);
    const times = dated.filter(name => name in drawn[page]).map(name => drawn[page][name].time);
    return times.length > 0 ? new Date(Math.min(...times)) : undefined;
}

function update() {
    const { page, responses, drawn, skills, urgent, fetching, importing, error, brief } = view;
    const past = isPast(view) ? view.past : undefined;
    // 다른 탭을 보는 동안 이어 받는 스킬은 그 탭의 받기를 막지 않아 세지 않는다.
    const isFetching = [...fetching].some(work => work !== "skills" || page === "skills") || importing.has(page) || past?.isFetching;
    const isDrawn = past ? past.isDrawn : page in drawn;
    const mark = (tab, isSelected) => Object.assign(tab, { ariaSelected: isSelected, tabIndex: isSelected ? 0 : -1 });
    for (const tab of tabs) {
        const isSelected = tab.dataset.tab === groupOf(page);
        mark(tab, isSelected);
        if (isSelected) tab.setAttribute("aria-controls", `panel-${page}`);
    }
    for (const row of rows) row.hidden = row.dataset.views !== groupOf(page);
    for (const choice of choices) {
        const isSelected = choice.dataset.page === page;
        mark(choice, isSelected);
        panel(choice.dataset.page).hidden = !isSelected || !isDrawn || Boolean(past);
    }
    dayBar.hidden = !past;
    panel("day").hidden = !past || !isDrawn;
    showUrgent(urgent);
    skills?.update(isFetching);
    const { loading, empty } = { ...choiceOf(page).dataset, ...pageOf(view, page) };
    const time = isDrawn && !past ? fetchedAt(view, page) : undefined;
    const fetched = time ? fetchedText(time) : "", state = isFetching ? "불러오는 중" : fetched;
    if (isDrawn && !past) {
        // 개요의 배너는 시각의 폭에 따라 그림의 자리가 달라진다. 받는 동안에도 보이는 값의 것을 둔다.
        write(panel(page).querySelector(".fetched"), page === "overview" ? fetched : state);
        // 비어 있는 화면은 받는 동안 데스크톱처럼 불러오는 중이라고 적는다. 스킬의 안내(id 가 있다)는 skills.js 가 맡는다.
        const title = panel(page).querySelector(".page-content > .guide:not([id]) h2");
        if (title) {
            title.dataset.title ??= title.textContent;
            write(title, isFetching ? loading : title.dataset.title);
        }
        if (page === "growth") loaded.growth.updateGrowth(panel(page).firstElementChild, view.ocid, drawn.growth.days !== responses.days);
    }

    // disabled 로 끄면 키보드로 누른 자리를 잃는다.
    refresh.ariaDisabled = isFetching || isLocked(page) ? "true" : null;
    refresh.querySelector("span").textContent = isFetching ? "불러오는 중" : "새로고침";
    refresh.title = `최신 값 다시 받기\n${state}`.trim();
    for (const work of ["union", "rest"]) {
        const button = element(`fetch-${work}`);
        if (!button) continue;
        button.ariaDisabled = refresh.ariaDisabled;
        button.dataset.title ??= button.textContent;
        write(button, fetching.has(work) ? button.dataset.loading : button.dataset.title);
    }
    notice.hidden = !error && !brief;
    notice.textContent = error ? messageOf(error) : brief?.text ?? "";
    element("notice-key").hidden = !error?.isKeyAdvised;
    // 배너와 경험치 바에 쓰여, 없으면 다른 것을 받았어도 보일 것이 없다.
    const hasNothing = !("basic" in responses);
    // 기본 정보는 왔는데 날짜별 기록을 읽거나 그리지 못했다. 없는 것이 아니므로 오류만 보인다.
    const isUnread = error && page in MODULES && !hasNothing;
    const guide = isDrawn ? undefined : isLocked(page) ? "page-locked" : isFetching ? "page-loading"
        // 다시 받아도 같을 오류에는 버튼을 두지 않는다.
        : error && !error.isLimited && !error.isUnknownId && (past || hasNothing) ? error.isOffline ? "page-offline" : "page-failed"
        : isUnread ? undefined : "page-empty";
    write(element("page-loading").querySelector("h2"), loading);
    write(element("page-empty").querySelector("h2"), empty);
    write(element("page-locked").querySelector("p"), PAGES[page].needsKey ?? "");
    for (const item of guides) item.hidden = item.id !== guide;
}

/** 같은 글자면 두어 화면 읽기가 다시 읽지 않는다. 배너에 적는 조회 시각은 비면 앞의 "·"까지 숨기고, 글자의 폭이 달라져 배너를 다시 맞춘다. */
function write(slot, text) {
    const note = slot.closest(".note");
    if (note) note.hidden = text === "";
    if (slot.textContent === text) return;
    slot.textContent = text;
    if (note) arrangeBanner(note.closest(".banner"));
}

screen.addEventListener("click", event => {
    const button = event.target.closest("button");
    if (!button) return;
    if ("page" in button.dataset) select(button.dataset.page);
    else if ("tab" in button.dataset) select(view.lastOf[button.dataset.tab] ?? button.dataset.tab);
    else if ("day" in button.dataset) {
        openDay(button.dataset.day);
        // 누른 버튼이 사라졌다. 앞뒤 버튼은 남고, 더 갈 날이 없으면 day.js 가 초점을 옮긴다.
        if (!button.checkVisibility()) focusTab();
    } else if (button === refresh || button.dataset.action === "refresh") {
        if (refresh.ariaDisabled) return;
        // 다시 받아도 이 창의 모듈은 옛것이다. 보던 탭은 history.state 로 다시 열린다.
        if (view.error?.isOutdated) {
            location.reload();
            return;
        }
        // 지난 하루는 달라지지 않으므로 받지 못했을 때만 다시 받는다. 받았으면 데스크톱처럼 최신 값을 받아 둔다.
        if (isPast(view) && !view.past.isDrawn) select(view.page);
        else fetchPage(view.page, { isRefresh: true });
        update();
        // 안내의 "다시 받기"는 누르면 사라진다. 같은 일을 하는 위의 버튼에서 다시 누를 수 있다.
        if (!button.checkVisibility()) refresh.focus();
    } else if (button.id === "fetch-union") {
        if (button.ariaDisabled) return;
        fetchPage("loadout", { isRefresh: true, calls: UNION });
        update();
    } else if (button.id === "fetch-rest") {
        if (button.ariaDisabled) return;
        // 풀지 못한 것을 두면 받은 지 얼마 안 됐다고 다시 부르지 않는다.
        const unread = unreadOf(view);
        view.responses = Object.fromEntries(Object.entries(view.responses).filter(([name]) => !unread.includes(name)));
        const rest = JSON.parse(button.dataset.rest), received = inputsOf(view, "overview", view.responses);
        fetchPage("overview", { isRefresh: true, calls: Object.keys(rest).filter(name => !(name in received)), rest, failures: {} });
        update();
    } else if (button.dataset.act === "show-cuts") {
        select("scheduler");
        focusTab();
        view.toBoss = { title: button.dataset.title };
        goToBosses();
    } else if (button.dataset.action === "open-growth") {
        // 채우는 버튼은 맨 위에 있다.
        delete view.scrolled.growth;
        select("growth");
        focusTab();
        view.isToUnfilled = true;
        goToUnfilled();
    } else if (button.dataset.act === "write-dummy") view.onDummy();
    else if ("summary" in button.dataset) copySummary(button);
});

// 탭은 화살표로 옮겨 다니고 Enter 나 Space 로 연다. 지나가기만 한 탭의 자료를 받지 않는다.
for (const list of [tabList, ...rows]) list.addEventListener("keydown", event => {
    const items = [...list.children], at = items.indexOf(document.activeElement);
    const next = { ArrowLeft: at - 1, ArrowRight: at + 1, Home: 0, End: -1 }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    items.at(next % items.length).focus();
});

/** 일정은 게임을 하는 동안 바뀐다. 일정을 보던 창으로 돌아오면 오래된 것만 다시 받는다. 그사이 자정이나 만료 시각을 넘겼으면 남은 날과 만료 탭의 배지도 다시 센다. 게임 창에서 오면 focus 만, 휴대폰에서는 visibilitychange 만 올 수 있어 둘 다 듣는다. */
function refreshOld() {
    if (document.hidden || screen.hidden || !view) return;
    if (view.page === "scheduler" && !view.isAdded) {
        const how = { isReturning: true };
        if (isBehind(view, "scheduler", how)) {
            fetchPage("scheduler", how);
            update();
        } else if ("overview" in view.drawn && hasEnded(view, "overview")) redrawBehind(view, "overview");
        return;
    }
    const page = view.page === "expiration" ? "expiration" : "overview";
    if (page in view.drawn && isChanged(view, page, view.responses)) redrawBehind(view, page);
}
window.addEventListener("focus", refreshOld);
document.addEventListener("visibilitychange", refreshOld);
// 다른 창에서 켠 물약을 따라간다. 그러지 않으면 꺼져 보이는 것을 눌렀을 때 꺼진다. 다른 탭은 일정을 열 때 맞춘다.
window.addEventListener("storage", ({ key }) => {
    if (key !== POTIONS || !view || screen.hidden) return;
    if (view.page === "scheduler") view.refilter?.();
    else refreshOld();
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
