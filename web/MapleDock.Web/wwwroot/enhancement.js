// 강화 통계 화면. 받은 이력을 브라우저가 세어, 서버가 감춰 그려 둔 표를 채운다.
import { saveChoices } from "./choices.js";
import { count, dayText, gearIn, grouped, guaranteesIn, keyOf, missing, namesIn, onlyText, percent, periodText, receivedDays, receiveDay, recentDays, shortDay, SOUL, starGearIn, takeDay, usualText } from "./enhancement-history.js";
import { callNexon, labelOfKey, leftToday, limitText, messageOf, receiveEach } from "./nexon.js";
import { all, choices } from "./picker.js";

const RATE_WIDTH = 56;
const BAR_HEIGHT = 56;
/** 장비별 표에서 한 번에 보이는 줄. 데스크톱의 EnhancementModel.GearPageSize 와 같다. */
const GEAR_PAGE = 60;
/** 줄이 많으면 끊어 보이는 표. */
const GEAR_TABLES = ["star-gear", "gear"];
/** 막대의 칸 밖을 눌러도 이만큼(px) 안이면 그날을 고른다. 휴대폰의 90일은 한 칸이 3px 이다. 데스크톱의 EnhancementView 와 같다. */
const REACH = 12;
const GRADE_CLASSES = { "레전드리": "legendary", "유니크": "unique", "에픽": "epic", "레어": "rare" };

const screen = document.getElementById("enhancement");
const part = name => screen.querySelector(`[data-part=${name}]`);
const periods = [...screen.querySelectorAll("[data-days]")];
const picker = part("character");
const fetchButton = part("fetch");
const stopButton = part("stop");
const soulChoice = part("soul");
const progress = screen.querySelector("progress");
const bars = screen.querySelector("[data-rows=days]");

/** 받은 하루하루의 시도. 이 창에만 두고, 새로고침하거나 키를 지우면 사라진다. */
let received = new Map();
let period = 7;
let character;
/** 막대를 눌러 고른 날. 없으면 기간 전체다. */
let picked;
const shownRows = {};
/** 공식 확률표. 오기 전이나 받지 못하면 보통 범위와 보장 횟수를 비운다. */
let odds;
let notice = "";
/** 마지막으로 셀 때 이력을 받을 수 있던 가장 최근 날. */
let lastDay;
/** 받는 중이면 멈추는 데 쓰는 것. */
let fetching;
let onRejectedKey;

export async function open(handlers) {
    ({ onRejectedKey } = handlers);
    loadOdds();
    // 하루 횟수를 키마다 세어, 이름표를 알아야 오늘 어디까지 되는지 적는다.
    await labelOfKey();
    update();
    screen.querySelector("h2").focus({ preventScroll: true });
}

/** 표가 없어도 횟수는 볼 수 있어 기다리지 않는다. 받지 못했으면 다음에 열 때 다시 받는다. */
async function loadOdds() {
    if (odds) return;
    try {
        const response = await fetch(screen.dataset.odds);
        if (!response.ok) return;
        odds = await response.json();
    } catch {
        return;
    }
    update();
}

/** 이름이 같은 캐릭터가 둘이면 어느 쪽인지 모른다. */
function worldOf(name) {
    const [found, other] = all().filter(character => character.name === name);
    return other ? undefined : found?.world;
}

const showFirstRows = () => GEAR_TABLES.forEach(name => shownRows[name] = GEAR_PAGE);
showFirstRows();

/** 키를 지웠다. 다음 키는 다른 계정일 수 있다. */
export function clear() {
    fetching?.abort();
    fetching = undefined;
    received = new Map();
    character = picked = undefined;
    showFirstRows();
    notice = "";
    for (const list of screen.querySelectorAll("[data-rows]")) list.replaceChildren();
    update();
}

/** 다른 화면으로 옮겨 가도 이어서 받는다. */
async function receive() {
    const mine = fetching = new AbortController();
    const into = received;
    const plan = missing(into, recentDays(period), choices.includesSoul);
    let finished = 0;
    notice = "";
    progress.max = plan.length;
    showProgress(finished);
    update();
    // 하루치(많아야 세 건)씩 부른다. 한꺼번에 부르면 그동안 연 스킬이 끝까지 기다린다.
    while (plan.length > 0) {
        const { day } = plan[0];
        const { failure } = await receiveEach(
            takeDay(plan).map(({ kind }) => kind),
            (kind, stopping) => receiveDay(kind, day, path => callNexon(path, mine.signal, { stopping, isBackground: true })),
            (kind, tries) => {
                into.set(keyOf(kind, day), tries);
                if (fetching === mine) showProgress(++finished);
            });
        // 그사이 키를 지웠다.
        if (fetching !== mine) return;
        if (!failure) continue;
        if (failure.isKeyRejected) {
            onRejectedKey(failure.message);
            return;
        }
        notice = mine.signal.aborted ? "멈췄습니다. 다시 누르면 남은 날부터 이어집니다."
            : failure.isDailyLimit ? `${messageOf(failure)} 내일 남은 날부터 이어서 받을 수 있습니다.`
            : receivedDays(into, recentDays(period)).length > 0 ? `${messageOf(failure)} 받은 날까지는 남아 있습니다.` : messageOf(failure);
        break;
    }
    fetching = undefined;
    update();
}

function showProgress(finished) {
    progress.value = finished;
    part("progress-text").textContent = `${finished} / ${progress.max}건`;
}

function update() {
    const days = recentDays(period);
    const left = missing(received, days, choices.includesSoul);
    const names = namesIn(received);
    if (!names.includes(character)) character = undefined;
    const whole = count(received, days, character, odds), { perDay } = whole;
    // 기간이나 캐릭터를 바꾸거나 새로 받아도, 고른 날이 기간에 남아 있고 강화한 날이면 그대로 둔다.
    if (!perDay.has(picked)) picked = undefined;
    const shown = picked ? [picked] : days, stats = picked ? count(received, shown, character, odds) : whole;
    lastDay = days.at(-1);

    for (const button of periods) button.ariaPressed = Number(button.dataset.days) === period;
    picker.replaceChildren(new Option("모든 캐릭터"), ...names.map(name => new Option(name, name, false, name === character)));
    part("character-box").hidden = names.length < 2;
    soulChoice.checked = choices.includesSoul;
    updateFetch(left);
    part("notice").textContent = notice;

    const isEmpty = stats.stars.length + stats.sources.length + stats.scrollTries === 0;
    screen.querySelector("#enhancement-none").hidden = !(isEmpty && left.length === 0);
    // 받는 동안에는 누르라는 버튼이 없다.
    const guide = screen.querySelector("#enhancement-missing"), complete = receivedDays(received, days).length;
    guide.hidden = !(isEmpty && left.length > 0 && !fetching);
    guide.querySelector("h2").textContent = complete > 0 ? `받은 ${complete}일에는 강화하지 않았습니다` : "받아 둔 강화 이력이 없습니다";
    part("statistics").hidden = isEmpty;
    if (isEmpty) return;
    showStatistics(stats, days);
    showDays(perDay, days);
    showStarGear(starGearIn(received, shown, character));
    // 쌓은 횟수는 지금까지의 것이라 지난 하루로 자르면 뜻이 없다.
    showGuarantees(picked ? [] : guaranteesIn(received, days, character, worldOf, odds));
    showGear(gearIn(received, shown, character));
}

function updateFetch(left) {
    const hadFocus = [fetchButton, stopButton].includes(document.activeElement);
    part("fetching").hidden = !fetching;
    fetchButton.hidden = Boolean(fetching) || left.length === 0;
    soulChoice.ariaDisabled = String(Boolean(fetching));
    part("status").textContent = fetching ? "" : left.length === 0 ? "이 기간의 이력이 모두 있습니다." : `호출 ${left.length}건 이상${limitOf(left)}`;
    // 누른 버튼이 사라지면 초점을 잃는다.
    if (hadFocus) (fetching ? stopButton : fetchButton.hidden ? periods.find(button => button.ariaPressed === "true") : fetchButton).focus();
}

/** 소울 잠재능력은 맨 뒤에 받는다. 다른 것이 남았으면 그것이 며칠까지 되는지 적고, 그것이 다 되면 소울 잠재능력이 며칠까지 되는지 적는다. */
function limitOf(left) {
    const souls = left.filter(({ kind }) => kind === SOUL).length;
    const others = left.filter(({ kind }) => kind !== SOUL);
    const leftForSouls = leftToday() - others.length;
    if (others.length > 0 && leftForSouls >= 0 && leftForSouls < souls) {
        return ` · 오늘 소울 잠재능력은 ${leftForSouls > 0 ? `약 ${leftForSouls}일까지` : "받지 못합니다"}`;
    }
    return others.length > 0 ? limitText(new Set(others.map(({ day }) => day)).size, others.length, souls) : limitText(souls, souls);
}

/** 고른 날의 줄. 첫 화면이 커지지 않게 여기서 만들고, character.css 없이도 열려 모양을 직접 적는다. */
const pickedRow = document.createElement("div");
const [earlierButton, laterButton] = ["앞서 강화한 날", "다음에 강화한 날"].map((name, at) => {
    const button = document.querySelectorAll("#day-bar .icon")[at].cloneNode(true);
    delete button.dataset.day;
    button.disabled = false;
    button.title = button.ariaLabel = name;
    return button;
});
const pickedText = document.createElement("span"), wholeButton = document.createElement("button");
pickedRow.className = "enhancement-fetch";
Object.assign(pickedRow.style, { marginTop: "4px", columnGap: "4px" });
pickedRow.role = "group";
pickedRow.ariaLabel = "고른 날";
pickedText.className = "number";
pickedText.role = "status";
Object.assign(pickedText.style, { flex: "1", fontWeight: "600" });
wholeButton.type = "button";
wholeButton.textContent = "기간 전체로";
pickedRow.append(earlierButton, laterButton, pickedText, wholeButton);
bars.parentElement.querySelector(".day-axis").after(pickedRow);

const barOf = day => bars.querySelector(`[data-day="${day}"]`);

/** 막대는 늘 기간 전체의 것이다. 강화한 날에만 누르는 칸을 덮고, Tab 은 그 가운데 하나에만 들른다. */
function showDays(perDay, days) {
    const held = bars.contains(document.activeElement) ? document.activeElement.dataset.day : undefined;
    const most = Math.max(1, ...[...perDay.values()].map(day => day.starforce + day.potential));
    const complete = receivedDays(received, days), unreceived = days.length - complete.length, enhanced = days.filter(day => perDay.has(day));
    part("unreceived").hidden = unreceived === 0;
    part("unreceived").textContent = `받지 않은 날 ${unreceived}일`;
    fill("days", days, (bar, day) => {
        const tries = perDay.get(day), { starforce, potential } = tries ?? { starforce: 0, potential: 0 };
        const tip = dayText(received, day, tries, choices.includesSoul);
        bar.title = tip;
        bar.classList.toggle("unreceived", !complete.includes(day));
        // 화면 읽기에는 강화한 날만 들려준다. 받지 않은 날은 범례에 센 수가 있다.
        if (tries) {
            write(bar, [tip]);
            bar.append(pickerOf(day, bar.querySelector("[data-text]"), day === (picked ?? enhanced.at(-1))));
        } else bar.ariaHidden = "true";
        bar.querySelector(".cube-part").style.height = `${BAR_HEIGHT * potential / most}px`;
        bar.querySelector(".star-part").style.height = `${BAR_HEIGHT * starforce / most}px`;
    });
    part("first-day").textContent = shortDay(days[0]);
    part("last-day").textContent = shortDay(days.at(-1));
    if (held) barOf(held)?.focus({ preventScroll: true });

    pickedRow.hidden = !picked;
    if (!picked) return;
    const at = enhanced.indexOf(picked);
    [[earlierButton, enhanced[at - 1]], [laterButton, enhanced[at + 1]]].forEach(([button, day]) => {
        button.dataset.to = day ?? "";
        button.ariaDisabled = day ? null : "true";
    });
    pickedText.textContent = onlyText(received, picked, choices.includesSoul);
}

function pickerOf(day, text, isStop) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "ghost";
    button.dataset.day = day;
    button.ariaPressed = String(day === picked);
    button.tabIndex = isStop ? 0 : -1;
    Object.assign(button.style, { position: "absolute", inset: "0", padding: "0", borderRadius: "3px", ...day === picked && { background: "var(--hover)", borderColor: "var(--primary)" } });
    button.append(text);
    return button;
}

/** 하루만 보거나 기간 전체로(undefined) 돌아간다. 넥슨은 부르지 않는다. */
function pick(day) {
    picked = day;
    showFirstRows();
    update();
}

/** 누른 자리에서 가장 가까운 강화한 날. */
function dayNear(x) {
    const gapOf = ({ left, right }) => Math.max(left - x, x - right, 0);
    const [near] = [...bars.querySelectorAll("button")].map(({ dataset, parentElement }) => ({ day: dataset.day, gap: gapOf(parentElement.getBoundingClientRect()) })).sort((a, b) => a.gap - b.gap);
    return near?.gap <= REACH ? near.day : undefined;
}

bars.addEventListener("click", ({ target, detail, clientX }) => {
    // 키보드로 누르면 자리가 없다.
    const day = target.dataset.day ?? (detail > 0 ? dayNear(clientX) : undefined);
    if (!day) return;
    pick(day === picked ? undefined : day);
    barOf(day)?.focus({ preventScroll: true });
});
bars.addEventListener("keydown", event => {
    const all = [...bars.querySelectorAll("button")], at = all.indexOf(event.target);
    const to = { ArrowLeft: at - 1, ArrowRight: at + 1, Home: 0, End: all.length - 1 }[event.key];
    if (at < 0 || to === undefined || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey) return;
    event.preventDefault();
    const next = all[Math.min(Math.max(to, 0), all.length - 1)];
    event.target.tabIndex = -1;
    next.tabIndex = 0;
    next.focus({ preventScroll: true });
});
pickedRow.addEventListener("click", ({ target }) => {
    const { to } = target.closest("button")?.dataset ?? {};
    if (to) pick(to);
    else if (target === wholeButton) {
        const day = picked;
        pick(undefined);
        // 누른 버튼이 사라졌다.
        barOf(day)?.focus({ preventScroll: true });
    }
});

function showStatistics({ stars, sources, characters, perDay, scrollTries, unknownResults }, days) {
    const sum = (rows, name) => rows.reduce((total, row) => total + row[name], 0);
    const [tries, successes, destroyed] = ["tries", "successes", "destroyed"].map(name => sum(stars, name));
    const [cubes, gradeUps] = ["tries", "successes"].map(name => sum(sources, name));
    const tiles = {
        starforce: [tries, tries > 0 ? `성공 ${grouped(successes)}회 · ${percent(successes, tries)}` : "-"],
        destroyed: [destroyed, tries > 0 ? `시도의 ${percent(destroyed, tries)}` : "-"],
        potential: [cubes, cubes > 0 ? `등급 상승 ${grouped(gradeUps)}회` : "-"],
        days: [perDay.size, periodText(received, days, choices.includesSoul)],
    };
    for (const [name, [value, caption]] of Object.entries(tiles)) write(screen.querySelector(`[data-tile=${name}]`), [grouped(value), caption]);
    screen.querySelector("[data-tile=days]").hidden = Boolean(picked);

    part("starforce-summary").textContent = `${tries}회 시도, 파괴 ${destroyed}회`;
    fill("starforce", stars, (row, { star, tries, successes, destroyed, usualSuccesses, usualDestroyed }) => {
        write(row, [`${star} → ${star + 1}성`, tries, successes, usualText(usualSuccesses), percent(successes, tries), destroyed, usualText(usualDestroyed)]);
        showRate(row, successes, tries);
        dimZero(row.lastElementChild, destroyed);
        allowBreaks(row);
    });
    part("scroll-notice").textContent = scrollTries > 0 ? `주문서나 특수 재화를 쓴 ${scrollTries}회는 표에서 뺐습니다.` : "";

    part("potential-summary").textContent = `${cubes}회`;
    fill("potential", sources, (row, { source, grade, isMiracle, canRise, tries, successes, usual }) => {
        write(row, [isMiracle ? `${source} · 미라클 타임` : source, canRise ? `${grade}에서` : grade, tries, canRise ? successes : "-", usualText(usual), canRise ? percent(successes, tries) : "-"]);
        colorGrade(row, grade);
        row.querySelector(".rate-bar").hidden = !canRise;
        showRate(row, successes, tries);
        allowBreaks(row);
    });
    part("usual-note").hidden = !stars.some(row => row.usualSuccesses ?? row.usualDestroyed) && !sources.some(row => row.usual);

    part("unknown").hidden = unknownResults.length === 0;
    part("unknown-results").textContent = unknownResults.map(({ result, tries }) => `${result} ${tries}회`).join(", ");

    part("characters").hidden = characters.length < 2;
    fill("characters", characters, (row, { name, starforce, destroyed, potential }) => {
        write(row, [name, starforce, destroyed, potential]);
        row.firstElementChild.title = name;
        dimZero(row.children[2], destroyed);
    });
}

function showStarGear(gear) {
    const title = part("star-gear").querySelector("th:last-child");
    title.textContent = picked ? "별" : "마지막 시도";
    // 휴대폰에서도 "17성 → 22성"이 한 줄에 든다.
    title.style.width = picked ? "92px" : "";
    fillGear("star-gear", gear, (row, { item, character, tries, destroyed, lastStar, lastUsed, stars }) => {
        write(row, [item, character, tries, destroyed, picked ? stars ?? "-" : `${lastStar}성`, shortDay(lastUsed)]);
        if (picked) row.querySelectorAll(".last-dot, .last-day").forEach(slot => slot.remove());
        dimZero(row.children[2], destroyed);
    });
}

function showGuarantees(guarantees) {
    part("guarantees").hidden = guarantees.length === 0;
    fill("guarantees", guarantees, (row, { place, source, grade, stack, guarantee, lastUsed }) => {
        write(row, [source, `${place} ·`, `${grade}에서`, stack, guarantee ?? "-", shortDay(lastUsed)]);
        colorGrade(row, grade);
    });
}

function showGear(gear) {
    fillGear("gear", gear, (row, { item, character, isAdditional, isSoul, grade, stack, tries, lastUsed }) => {
        write(row, [item, `${character} · ${isSoul ? "소울" : isAdditional ? "에디셔널" : "잠재"}`, grade, stack ? `· ${stack}번 쌓음` : "", tries, shortDay(lastUsed)]);
        colorGrade(row, grade);
    });
}

function fillGear(name, gear, show) {
    const left = gear.length - shownRows[name];
    part(name).hidden = gear.length === 0;
    fill(name, gear.slice(0, shownRows[name]), show);
    screen.querySelector(`[data-more=${name}]`).textContent = left > 0 ? `장비 더 보기 (${left}개 남음)` : "";
}

/** 장비별 표의 줄로 초점을 옮긴다. 그 줄이 없거나 표가 숨었으면 제목이다. */
function focusGear(name, index) {
    let row = screen.querySelector(`[data-rows=${name}]`)?.children[index];
    if (!row?.checkVisibility()) row = screen.querySelector("h2");
    row.tabIndex = -1;
    row.focus({ preventScroll: true });
}

/** 창으로 돌아왔을 때 받을 수 있는 가장 최근 날이 바뀌었으면 다시 센다. 넥슨은 부르지 않는다. 게임 창에서 오면 focus 만, 휴대폰에서는 visibilitychange 만 올 수 있어 둘 다 듣는다. */
function recount() {
    if (document.hidden || screen.hidden || fetching || lastDay === recentDays(1)[0]) return;
    notice = "";
    show();
}

/** 받은 이력으로 다시 그린다. 캐릭터 목록이 나중에 오면 이름으로 월드를 찾을 수 있다. */
export function show() {
    const focused = document.activeElement;
    const list = focused.closest("[data-rows]"), row = [...list?.children ?? []].indexOf(focused);
    const hadFocus = screen.contains(focused);
    update();
    // 줄은 새로 놓이고, 기간에서 빠진 것이 있으면 더 보기 버튼이나 통계가 숨는다.
    // 막대는 다시 그리며 초점을 이미 옮겼다. 숨은 줄에는 브라우저가 초점을 잠깐 남겨 둔다.
    if (hadFocus && !focused.checkVisibility() && [focused, document.body].includes(document.activeElement)) focusGear(list?.dataset.rows, row);
}
window.addEventListener("focus", recount);
document.addEventListener("visibilitychange", recount);

/** 서버가 그려 둔 줄을 베껴 채운다. */
function fill(name, items, show) {
    const list = screen.querySelector(`[data-rows=${name}]`);
    const sample = screen.querySelector(`[data-row=${name}]`).content.firstElementChild;
    list.replaceChildren(...items.map(item => {
        const row = sample.cloneNode(true);
        show(row, item);
        return row;
    }));
}

const write = (box, texts) => box.querySelectorAll("[data-text]").forEach((slot, index) => slot.textContent = texts[index]);
/** 범위가 한 줄에 들어가지 않을 때만 "~" 뒤에서 줄을 바꾼다. 막으면 글자를 키운 휴대폰에서 표가 화면을 넘는다. */
const allowBreaks = row => row.querySelectorAll(".usual").forEach(slot => {
    const [word, from, to] = slot.textContent.split(/[ ~]/);
    if (!to) return;
    const range = document.createElement("span");
    range.append(`${from}~`, document.createElement("wbr"), to);
    slot.replaceChildren(`${word} `, range);
});
const showRate = (row, count, total) => row.querySelector(".rate-bar span").style.width = `${RATE_WIDTH * count / total}px`;
const colorGrade = (row, grade) => grade && row.querySelector(".grade").classList.add(GRADE_CLASSES[grade]);
const dimZero = (cell, number) => cell.classList.toggle("secondary", number === 0);

screen.addEventListener("click", ({ target }) => {
    if (target === fetchButton) receive();
    else if (target === stopButton) fetching?.abort();
    else if (target.dataset.more) {
        const name = target.dataset.more, first = shownRows[name];
        shownRows[name] += GEAR_PAGE * 2;
        update();
        // 버튼이 없어지거나 저 아래로 밀리므로 새로 보인 첫 줄부터 이어 읽게 한다.
        focusGear(name, first);
    } else if (target.dataset.days) {
        period = Number(target.dataset.days);
        showFirstRows();
        notice = "";
        update();
    }
});
picker.addEventListener("change", () => {
    character = picker.selectedIndex === 0 ? undefined : picker.value;
    showFirstRows();
    notice = "";
    update();
});
// 받는 동안에는 바꾸지 않는다. disabled 로 끄면 초점을 잃는다.
soulChoice.addEventListener("click", event => {
    if (fetching) event.preventDefault();
});
soulChoice.addEventListener("change", () => {
    choices.includesSoul = soulChoice.checked;
    saveChoices(choices);
    notice = "";
    update();
});
// 다른 탭에서 바꾼 것을 따라간다. 바뀐 값은 picker.js 가 먼저 읽는다.
window.addEventListener("storage", ({ key }) => {
    if (key === "choices") update();
});
