import { labelOf } from "./choices.js";
import { render } from "./fragments.js";
import { callNexon, hasKey, labelOfKey, messageOf, notLoaded, removeKey, saveKey } from "./nexon.js";
import * as picker from "./picker.js";

const element = id => document.getElementById(id);
const input = element("key");
const saveButton = element("save-key");
const keyError = element("key-error");
const syncButton = element("sync");
const tools = element("tools");
const libraryError = element("library-error");
const screens = ["key-setup", "load-failed", "loading", "offline", "list-failed", "no-characters", "picker", "character", "news", "weekly-boss", "enhancement"].map(element);

/** 서버는 한동안 부르지 않으면 꺼진다. 이보다 오래 다른 탭에 있다 돌아오면 미리 깨운다. */
const AWAY = 5 * 60 * 1000;

/** 도구의 화면. 모듈은 처음 열 때 받아 module 에 둔다. needsList 는 캐릭터 목록이 있어야 쓰는가다. */
const toolScreens = {
    news: { button: element("open-news"), load: () => import("./news.js"), needsList: false },
    "weekly-boss": { button: element("open-weekly-boss"), load: () => import("./weekly-boss.js"), needsList: true },
    enhancement: { button: element("open-enhancement"), load: () => import("./enhancement.js"), needsList: false },
};

/** 첫 화면에는 쓰지 않는 모듈. 키가 있을 때 받는다. */
let character, looks;
/** 받는 중인 캐릭터 목록. 새로 부르면 앞의 것을 버린다. */
let syncing;
/** 목록이 없는 동안 고르기 대신 보일 화면. */
let emptyScreen;
/** 키를 지운 것을 다른 창과 알리는 통로. */
let removals;
let leftAt;

// 서체는 주소의 지문을 서버만 알아 CSS 대신 여기서 알린다. 그 글자가 화면에 나올 때 받는다.
document.fonts.add(new FontFace("Maplestory", `url("${document.body.dataset.font}")`, { weight: "700", display: "swap" }));

/** 캐릭터 목록이 없어도 쓰는 도구를 보고 있는가. */
const isAtTool = () => toolScreens[document.body.dataset.screen]?.needsList === false;

function show(id) {
    for (const screen of screens) screen.hidden = screen.id !== id;
    document.body.dataset.screen = id;
    if (id !== "picker") looks?.stop();
    askToForget(false);
    for (const [name, { button }] of Object.entries(toolScreens)) button.ariaCurrent = name === id ? "true" : null;
    window.scrollTo(0, 0);
}

/** 목록이 없어도 도구는 쓰므로, 그 화면이면 돌아올 때 보인다. */
function showEmpty(id) {
    emptyScreen = id;
    if (!isAtTool()) show(id);
}

/** 받지 못하면 모듈 없이(undefined) 끝난다. 그사이 다른 화면으로 옮겨 갔을 수 있어 알리는 것은 부른 쪽이 한다. */
const load = module => module.catch(() => undefined);

/** 뒤로 가기와 새로고침으로 돌아올 자리를 브라우저의 기록에 적는다. 주소에는 아무것도 남기지 않고, 캐릭터는 이름표로만 적는다. day 는 이날 보기로 보는 지난 날짜다. 앞뒤 날로 옮기는 것은 새 자리가 아니어서, 뒤로 가면 기록으로 돌아온다. 저절로 처음 연 화면은 새 자리가 아니다. 도구의 화면은 저절로 열리지 않으므로, 목록을 기다리다 눌러도 새 자리다. */
function remember(place) {
    const { state } = history;
    const isSame = ["screen", "label", "page"].every(name => state?.[name] === place[name]);
    if (!state && !(place.screen in toolScreens) || isSame && state.day && place.day) history.replaceState(place, "");
    else if (!isSame || state.day !== place.day) history.pushState(place, "");
}

/** 적어 둔 자리로 간다. 적은 것이 없으면 대표 캐릭터, 갈 곳이 없으면 고르기다. */
function goTo(place) {
    if (place?.screen in toolScreens) {
        openTool(place.screen);
        return;
    }
    if (picker.isEmpty()) {
        show(emptyScreen);
        return;
    }
    const chosen = place ? picker.find(place.label) : picker.mainCharacter();
    if (chosen) {
        openCharacter(chosen, place?.page, place?.day);
        return;
    }
    // 사라진 캐릭터의 자리는 고르기로 바꿔 적는다.
    if (place?.label) history.replaceState(null, "");
    openPicker();
    picker.focusOpened();
}

function openPicker(world) {
    // 누른 월드의 그림만 받는다.
    looks.stop();
    show("picker");
    picker.showWorld(world);
    looks.show(picker);
    remember({ screen: "picker" });
}

async function openTool(name) {
    const tool = toolScreens[name];
    remember({ screen: name });
    // 목록이 오면 적어 둔 자리로 간다.
    if (tool.needsList && picker.isEmpty()) {
        show(emptyScreen);
        return;
    }
    show(name);
    picker.update();
    tool.module ??= await load(tool.load());
    if (document.body.dataset.screen !== name) return;
    if (tool.module) tool.module.open({ onRejectedKey: forgetKey, onOpen: chosen => openCharacter(chosen, "scheduler") });
    else show("load-failed");
}

function openCharacter(chosen, page, day) {
    show("character");
    picker.setActive(chosen);
    character.open(chosen, {
        page, day,
        schedule: toolScreens["weekly-boss"].module?.scheduleOf(chosen),
        onPage: (page, day) => remember({ screen: "character", label: chosen.label, page, day }),
        onBasic: basic => {
            picker.setBasic(chosen, basic);
            looks.remember(chosen, basic);
        },
        onRejectedKey: forgetKey,
    });
}

/** 계정의 캐릭터를 불러온다. 처음이면 보던 자리나 대표 캐릭터를 열고, 다시 부른 것이면 보던 화면을 그대로 둔다. */
async function sync() {
    syncing?.abort();
    const mine = syncing = new AbortController();
    const isFirst = picker.isEmpty();
    tools.hidden = false;
    syncButton.disabled = false;
    // disabled 로 끄면 키보드로 누른 자리를 잃는다.
    syncButton.ariaDisabled = "true";
    libraryError.textContent = "";
    if (isFirst) showEmpty("loading");
    removals ??= openRemovals();
    const loading = load(Promise.all([import("./character.js"), import("./looks.js")]));
    try {
        const { numbered, ocids } = withoutIdentifiers(await callNexon("character/list", mine.signal));
        const [content, labels] = await Promise.all([render("characters", numbered, mine.signal), Promise.all(ocids.map(labelOf))]);
        [character, looks] = await loading ?? [];
        if (syncing !== mine) return;
        if (!character) {
            if (isAtTool()) libraryError.textContent = messageOf(notLoaded());
            showEmpty("load-failed");
            return;
        }
        picker.fill(content, ocids, labels);
        character.keepOnly(ocids);
        if (picker.isEmpty()) {
            character.close();
            showEmpty("no-characters");
        } else if (isFirst ? !isAtTool() : document.body.dataset.screen === "character" && !picker.openedCharacter()) goTo(history.state);
        else if (document.body.dataset.screen === "picker") looks.show(picker);
        else if (document.body.dataset.screen === "weekly-boss") toolScreens["weekly-boss"].module?.show();
    } catch (error) {
        if (syncing !== mine) return;
        if (error.isKeyRejected) {
            forgetKey(error.message);
            return;
        }
        if (!isFirst || error.isOffline || isAtTool()) libraryError.textContent = messageOf(error);
        if (isFirst) {
            element("list-failed").querySelector("p").textContent = messageOf(error);
            showEmpty(error.isOffline ? "offline" : "list-failed");
        }
    } finally {
        if (syncing === mine) syncButton.ariaDisabled = null;
    }
}

/** 받는 중에 누르면 멈춘다. */
async function fillLooks() {
    libraryError.textContent = "";
    if (looks.isFilling()) {
        looks.stop();
        looks.show(picker);
        return;
    }
    try {
        await looks.fill(picker);
    } catch (error) {
        if (error.isKeyRejected) forgetKey(error.message);
        else libraryError.textContent = messageOf(error);
    }
}

/** ocid 에는 키의 뒷부분이 들어 있을 수 있다. 서버에는 번호로 바꿔 보내고 원래 값은 여기에만 둔다. 화면에 쓰지 않는 계정 식별자는 뺀다. */
function withoutIdentifiers(response) {
    const ocids = [];
    const numbered = JSON.stringify(JSON.parse(response), (name, value) =>
        name === "account_id" ? undefined : name === "ocid" && value ? String(ocids.push(value) - 1) : value);
    return { numbered, ocids };
}

/** 대표와 숨긴 캐릭터, 주간 보스와 강화 통계에서 고른 것, 날짜별 기록은 남긴다. */
function forgetKey(reason = "") {
    syncing?.abort();
    syncing = undefined;
    removeKey();
    character?.close();
    looks?.forget();
    picker.clear();
    for (const { module } of Object.values(toolScreens)) module?.clear();
    history.replaceState(null, "");
    tools.hidden = true;
    syncButton.disabled = true;
    libraryError.textContent = "";
    keyError.textContent = reason;
    show("key-setup");
    input.focus();
}

/** 키를 지우라고 했을 때. 주간 보스와 강화 통계에서 고른 것, 날짜별 기록도 지운다. 채우던 것을 멈춘 뒤에 지워야 다시 쌓이지 않으므로, 다른 창에서 지웠어도 창마다 한 번 더 지운다. */
async function forgetAll(reason) {
    forgetKey(reason);
    picker.forgetToolChoices();
    try {
        await (await import("./days.js")).clearDays();
    } catch {
        keyError.textContent = "날짜별 기록을 지우지 못했습니다. 키를 다시 넣고 한 번 더 지워 주세요.";
    }
}

/** 창을 복제하면 키도 복사된다. 한 창에서 지우면 같은 키를 둔 다른 창에서도 지운다. 저장소를 막은 브라우저는 통로도 막을 수 있어 키를 저장한 뒤에 연다. */
function openRemovals() {
    const channel = new BroadcastChannel("removed-keys");
    channel.addEventListener("message", async ({ data }) => {
        if (hasKey() && data === await labelOfKey()) forgetAll("다른 창에서 키를 지웠습니다.");
    });
    return channel;
}

/** 데스크톱의 설정처럼 버튼 자리에서 한 번 더 묻는다. 다른 화면으로 가면 접는다. */
function askToForget(isAsking) {
    element("forget-key").hidden = isAsking;
    element("forget-confirm").hidden = !isAsking;
}

const allowSaving = () => saveButton.disabled = input.value === "";

input.addEventListener("input", allowSaving);
element("key-form").addEventListener("submit", event => {
    event.preventDefault();
    try {
        saveKey(input.value);
    } catch (error) {
        keyError.textContent = messageOf(error);
        return;
    }
    input.value = "";
    keyError.textContent = "";
    allowSaving();
    sync();
});
element("forget-key").addEventListener("click", () => {
    askToForget(true);
    element("keep-key").focus();
});
element("keep-key").addEventListener("click", () => {
    askToForget(false);
    element("forget-key").focus();
});
element("remove-key").addEventListener("click", () => {
    // 이름표는 지우기 전의 키로 만든다.
    labelOfKey().then(label => removals.postMessage(label));
    forgetAll();
});
for (const [name, { button }] of Object.entries(toolScreens)) button.addEventListener("click", () => openTool(name));
element("switcher").addEventListener("click", () => openPicker(picker.activeCharacter().world));
element("worlds").addEventListener("click", event => {
    const row = event.target.closest("[data-world]");
    if (row) openPicker(row.dataset.world);
});
element("picker").addEventListener("click", event => {
    const button = event.target.closest("[data-action]");
    if (!button) return;
    if (button.dataset.action === "fill") {
        fillLooks();
        return;
    }
    const chosen = picker.press(button);
    if (chosen) openCharacter(chosen);
    // 숨긴 캐릭터를 펼치거나 다시 보이면 놓인 카드가 바뀐다.
    else looks.show(picker);
});
for (const button of [syncButton, ...document.querySelectorAll("[data-action=sync]")]) button.addEventListener("click", () => {
    if (syncButton.ariaDisabled) return;
    sync();
    // 안내의 버튼은 누르면 사라진다. 같은 일을 하는 위의 버튼에서 다시 누를 수 있다.
    if (!button.checkVisibility()) syncButton.focus();
});

document.addEventListener("visibilitychange", () => {
    if (document.hidden) {
        leftAt = Date.now();
    } else if (hasKey() && Date.now() - leftAt >= AWAY) {
        // 빈 목록을 그리게 해 서버만 깨운다. 실패해도 할 일이 없다.
        render("characters", '{"account_list":[]}').catch(() => {});
    }
});

/** 30일이 지난 날짜별 기록은 키가 없어도 지운다. 기록을 둔 적이 없는 브라우저에서는 그 모듈을 받지 않는다. */
async function dropOldDays() {
    if ((await indexedDB.databases()).length > 0) await (await import("./days.js")).dropExpired();
}

// 다른 창에서 다시 보이게 한 캐릭터는 picker.js 가 이미 카드로 놓았다.
window.addEventListener("storage", ({ key }) => {
    if (key === "choices" && document.body.dataset.screen === "picker") looks.show(picker);
});

window.addEventListener("popstate", ({ state }) => {
    if (hasKey()) goTo(state);
});

// 보던 자리는 화면마다 스스로 되돌린다.
history.scrollRestoration = "manual";
document.body.dataset.ready = "";
allowSaving();
// 저장소가 막혔으면 지울 것도 없다. 남은 것이 있어도 읽을 때 한 번 더 거른다.
dropOldDays().catch(() => {});
if (hasKey()) {
    sync();
    if (history.state?.screen in toolScreens) openTool(history.state.screen);
} else if (document.body.dataset.screen === "load-failed") {
    // 확장 프로그램처럼 남의 스크립트가 낸 오류였다.
    show("key-setup");
}
