// 소식 화면. 열 때만 넥슨에서 셋을 받고, 줄은 서버가 그린다. NewsModel.cs 와 같은 규칙이다.
import { render } from "./fragments.js";
import { fetchNexon, fetchedText, isRecent, koreanDay, messageOf, receiveEach, updateMinutes } from "./nexon.js";

/** 넥슨 주소의 이름. 받는 차례다. */
const NAMES = ["notice-event", "notice-update", "notice"];

const element = id => document.getElementById(id);
const screen = element("news");
const cards = element("news-cards");
const notice = element("news-notice");
const fetchedTime = element("news-time");
const refreshButton = element("refresh-news");

/** 받은 응답 { 이름: { body, time } }. 이 창에만 두고, 새로고침하거나 키를 지우면 사라진다. */
let answers = {};
/** 카드를 그린 한국 날짜. 남은 날은 그린 날에 센 것이다. 받은 것을 아직 그리지 못했으면 undefined 다. */
let drawnOn;
/** 받는 중이면 그것을 끊을 AbortController. */
let fetching;
/** 받아 둔 것으로 다시 그리는 중이면 그것을 끊을 AbortController. 받기를 막지 않게 따로 둔다. */
let redrawing;
let handlers;
/** 지난번에 본 목록마다 가장 늦은 등록 시각 { 이름: 시각 }. 이 브라우저에만 두고, 키나 저장한 것을 지울 때 app.js 가 지운다. */
const SEEN = "news-seen";
/** 새 글을 가르는 값. 다른 화면에 다녀와도 표시가 남게, 창을 열고 처음 열 때나 날이 바뀐 뒤 열 때(seenOn)만 저장한 것으로 바꾼다. */
let seen, seenOn;

/** onRejectedKey 는 넥슨이 키를 거절했을 때 부른다. */
export function open(given) {
    handlers = given;
    element("news-title").focus({ preventScroll: true });
    const today = koreanDay(new Date());
    if (seenOn !== today) {
        [seen, seenOn] = [savedSeen(), today];
        drawnOn = undefined;
    }
    if (!fetching) load("");
}

/** 키를 지웠을 때. 받던 것도 끊는다. */
export function clear() {
    fetching?.abort();
    redrawing?.abort();
    fetching = redrawing = undefined;
    answers = {};
    drawnOn = seenOn = undefined;
    cards.replaceChildren();
    fetchedTime.textContent = "";
    tell("");
    update();
}

refreshButton.addEventListener("click", () => {
    if (!refreshButton.ariaDisabled) load(`받은 지 ${updateMinutes()}분이 안 돼 다시 부르지 않았습니다.`);
});

/** 창으로 돌아왔을 때 날이 바뀌었거나 그리지 못한 것이 있으면 받아 둔 것으로 다시 그린다. 게임 창에서 오면 focus 만, 휴대폰에서는 visibilitychange 만 올 수 있어 둘 다 듣는다. */
async function recount() {
    if (document.hidden || screen.hidden || fetching || redrawing || drawnOn === koreanDay(new Date()) || Object.keys(answers).length === 0) return;
    const mine = redrawing = new AbortController();
    tell("");
    try {
        if (await draw({}, mine.signal)) tell(notice.dataset.partlyFailed);
    } catch (error) {
        if (redrawing === mine) tell(messageOf(error));
    } finally {
        if (redrawing === mine) {
            redrawing = undefined;
            update();
        }
    }
}
window.addEventListener("focus", recount);
document.addEventListener("visibilitychange", recount);

/** 받은 지 얼마 안 된 것은 빼고 받는다. 부를 것이 없으면 still 을 알리고, 날이 바뀌었거나 그리지 못한 것이 있을 때만 다시 그린다. */
async function load(still) {
    const wanted = NAMES.filter(name => !isRecent(answers[name]?.time));
    tell(wanted.length === 0 ? still : "");
    if (wanted.length === 0 && drawnOn === koreanDay(new Date())) return;
    redrawing?.abort();
    redrawing = undefined;
    const mine = fetching = new AbortController();
    update();
    try {
        const { received, failure } = await receiveEach(wanted, (name, stopping) => fetchNexon(name, mine.signal, { stopping }));
        if (fetching !== mine) return;
        if (failure?.isKeyRejected) {
            handlers.onRejectedKey(failure.message);
            return;
        }
        const isUnreadable = await draw(received, mine.signal);
        if (fetching !== mine) return;
        // 한 종류만의 오류는 카드에 드러난다. 까닭의 문구는 캐릭터를 부를 때의 것이라 쓰지 않는다.
        if (failure) tell(failure.isLimited ? notice.dataset.partlyFailed : messageOf(failure), failure.isKeyAdvised);
        else if (isUnreadable) tell(notice.dataset.partlyFailed);
    } catch (error) {
        if (fetching === mine) tell(messageOf(error));
    } finally {
        if (fetching === mine) {
            fetching = undefined;
            update();
        }
    }
}

/** 새로 받은 것을 더해 그린다. 풀리지 않는 것이 있으면 참이고, 그것은 앞서 받은 것으로 되돌린다. */
async function draw(received, signal) {
    const [before, drawnBefore] = [answers, drawnOn];
    drawnOn = undefined;
    answers = { ...before, ...received };
    let content;
    try {
        content = await render("news", bodies(), signal);
    } catch (error) {
        // 받은 자료 탓이면 두어도 또 그리지 못한다.
        if (error.isLimited && !signal.aborted) [answers, drawnOn] = [before, drawnBefore];
        throw error;
    }
    const unreadable = content.firstElementChild.dataset.unreadable?.split(" ") ?? [];
    if (signal.aborted) return false;
    for (const name of unreadable) {
        if (before[name]) answers[name] = before[name];
        else delete answers[name];
    }
    if (unreadable.some(name => name in answers)) content = await render("news", bodies(), signal);
    if (signal.aborted) return false;
    const times = Object.values(answers).map(({ time }) => time);
    fetchedTime.textContent = times.length > 0 ? fetchedText(new Date(Math.min(...times))) : "";
    // 읽던 줄에 초점이 있었으면 같은 글의 줄로 돌려준다.
    const focused = cards.contains(document.activeElement) ? document.activeElement.href : undefined;
    cards.replaceChildren(content);
    if (focused) [...cards.querySelectorAll("a")].find(({ href }) => href === focused)?.focus({ preventScroll: true });
    drawnOn = koreanDay(new Date());
    remember();
    return unreadable.length > 0;
}

function savedSeen() {
    try {
        return { ...JSON.parse(localStorage.getItem(SEEN)) };
    } catch {
        return {};
    }
}

/** 그린 목록을 다음에 견줄 값으로 남긴다. 받지 못했거나 빈 목록에는 시각이 없어 그대로 둔다. */
function remember() {
    const saved = savedSeen();
    for (const { dataset: { name, latest } } of cards.querySelectorAll("[data-latest]")) {
        // 처음 본 목록이다. 창을 둔 동안 더 올라온 것부터 새 글이다.
        seen[name] ??= latest;
        if (!(saved[name] >= latest)) saved[name] = latest;
    }
    try {
        localStorage.setItem(SEEN, JSON.stringify(saved));
    } catch {
        // 막힌 저장소면 새 글을 표시하지 못할 뿐이다.
    }
}

/** 넥슨이 준 글을 그대로 이어 붙인다. */
const bodies = () => `{${[`"seen":${JSON.stringify(seen)}`, ...Object.entries(answers).map(([name, { body }]) => `"${name}":${body}`)].join()}}`;

function tell(text, isKeyAdvised = false) {
    notice.textContent = text;
    notice.hidden = text === "";
    element("news-key").hidden = !isKeyAdvised;
}

function update() {
    refreshButton.ariaDisabled = fetching ? "true" : null;
    refreshButton.querySelector("span").textContent = fetching ? "불러오는 중" : "새로고침";
    cards.hidden = cards.childElementCount === 0;
    element("news-loading").hidden = !cards.hidden || !fetching;
}
