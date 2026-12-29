import { callNexon, hasKey, labelOfKey, messageOf, notLoaded, removeKey, saveKey } from "./nexon.js";
import * as picker from "./picker.js";

const element = id => document.getElementById(id);
const input = element("key");
const saveButton = element("save-key");
const keyError = element("key-error");
const syncButton = element("sync");
const enterButton = element("enter-key");
const toolsTitle = element("tools-title");
const libraryError = element("library-error");
const screens = ["key-setup", "load-failed", "loading", "offline", "list-failed", "no-characters", "picker", "character", "news", "weekly-boss", "enhancement", "listing", "dummy-damage"].map(element);

/** 도구의 화면. 모듈은 처음 열 때 받아 module 에 둔다. needsList 는 캐릭터 목록이 있어야 쓰는가다. */
const toolScreens = {
    news: { button: element("open-news"), load: () => import("./news.js"), needsList: false },
    "weekly-boss": { button: element("open-weekly-boss"), load: () => import("./weekly-boss.js"), needsList: true },
    enhancement: { button: element("open-enhancement"), load: () => import("./enhancement.js"), needsList: false },
    listing: { button: element("open-listing"), load: () => import("./listing.js"), needsList: false },
    "dummy-damage": { button: element("open-dummy-damage"), load: () => import("./dummy-damage.js"), needsList: true },
};

/** 첫 화면에는 쓰지 않는 모듈. 키가 있을 때 받는다. */
let character, library, looks;
/** 받았거나 받는 중인 character.css. */
let style;
/** 받는 중인 캐릭터 목록. 새로 부르면 앞의 것을 버린다. */
let syncing;
/** 목록이 없는 동안 고르기 대신 보일 화면. */
let emptyScreen;
/** 키를 지운 것을 다른 창과 알리는 통로. */
let removals;

// 서체는 주소의 지문을 서버만 알아 CSS 대신 여기서 알린다. 그 글자가 화면에 나올 때 받는다.
document.fonts.add(new FontFace("Maplestory", `url("${document.body.dataset.font}")`, { weight: "700", display: "swap" }));

/** 캐릭터 목록이 없어도 쓰는 도구를 보고 있는가. */
const isAtTool = () => toolScreens[document.body.dataset.screen]?.needsList === false;

function show(id) {
    for (const screen of screens) screen.hidden = screen.id !== id;
    document.body.dataset.screen = id;
    if (id !== "picker") looks?.stop();
    askToForget(false);
    // 키가 있어야 쓰는 도구는 app.css 가 이것으로 가린다. 처음에는 stored-key.js 가 붙인다.
    document.documentElement.classList.toggle("has-key", hasKey());
    // 키 없이 도구를 보는 동안에는 불러오기 자리에 키 화면으로 가는 버튼을 둔다.
    enterButton.hidden = hasKey() || id === "key-setup";
    syncButton.hidden = !enterButton.hidden;
    for (const [name, { button }] of Object.entries(toolScreens)) button.ariaCurrent = name === id ? "true" : null;
    window.scrollTo(0, 0);
}

/** 목록이 없어도 도구는 쓰므로, 그 화면이면 돌아올 때 보인다. */
function showEmpty(id) {
    emptyScreen = id;
    if (!isAtTool()) show(id);
}

/** 받지 못하면 undefined 다. 그사이 다른 화면으로 옮겨 갔을 수 있어 알리는 것은 부른 쪽이 한다. */
const load = module => module.catch(() => undefined);

/** 캐릭터 목록이 와야 보이는 화면의 모양을 받는다. 그 화면을 열기 전에 기다려 모양 없이 비치지 않는다. 받지 못했으면 다음에 다시 부른다. */
function loadStyle() {
    return style ??= new Promise((resolve, reject) => {
        const link = document.createElement("link");
        link.rel = "stylesheet";
        link.href = document.body.dataset.style;
        link.onload = resolve;
        link.onerror = () => {
            style = undefined;
            link.remove();
            reject();
        };
        document.head.append(link);
    });
}

/** 뒤로 가기와 새로고침으로 돌아올 자리를 브라우저의 기록에 적는다. 캐릭터는 이름표로만 적는다. 이날 보기(day)에서 날을 옮기는 것과 저절로 처음 연 화면은 새 자리가 아니다. */
function remember(place) {
    const { state } = history;
    const isSame = ["screen", "label", "page"].every(name => state?.[name] === place[name]);
    if (!state && !(place.screen in toolScreens) || isSame && state.day && place.day) history.replaceState(place, "");
    else if (!isSame || state.day !== place.day) history.pushState(place, "");
}

/** 적어 둔 자리로 간다. 없으면 마지막에 본 즐겨찾기, 그것도 없으면 고르기다. 키가 없으면 키 없이 쓰는 도구 말고는 키 화면이다. */
function goTo(place) {
    const tool = toolScreens[place?.screen];
    if (tool && (hasKey() || "keyless" in tool.button.dataset)) {
        openTool(place.screen);
        return;
    }
    if (!hasKey()) {
        show("key-setup");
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
    if (tool.module) tool.module.open({ onRejectedKey: forgetKey, onOpen: openCharacter });
    else show("load-failed");
}

/** isToBosses 는 일정을 보스가 보이는 자리로 여는가다. */
function openCharacter(chosen, page, day, isToBosses) {
    show("character");
    picker.setActive(chosen);
    character.open(chosen, {
        page, day, isToBosses,
        received: { scheduler: toolScreens["weekly-boss"].module?.scheduleOf(chosen), ...toolScreens["dummy-damage"].module?.receivedOf(chosen) },
        onPage: (page, day) => remember({ screen: "character", label: chosen.label, page, day }),
        onBasic: basic => {
            picker.setBasic(chosen, basic);
            looks.remember(chosen, basic);
        },
        onDummy: () => openTool("dummy-damage"),
        onRejectedKey: forgetKey,
    });
}

/** 계정의 캐릭터를 불러온다. 처음이면 보던 자리나 즐겨찾기를 열고, 다시 부른 것이면 보던 화면을 그대로 둔다. */
async function sync() {
    syncing?.abort();
    const mine = syncing = new AbortController();
    const isFirst = picker.isEmpty();
    syncButton.disabled = false;
    // disabled 로 끄면 키보드로 누른 자리를 잃는다.
    syncButton.ariaDisabled = "true";
    libraryError.textContent = "";
    if (isFirst) showEmpty("loading");
    removals ??= openRemovals();
    const loading = load(Promise.all([import("./character.js"), import("./library.js"), import("./looks.js"), loadStyle()]));
    try {
        const list = await callNexon("character/list", mine.signal);
        [character, library, looks] = await loading ?? [];
        if (syncing !== mine) return;
        if (!character) {
            if (isAtTool()) libraryError.textContent = messageOf(notLoaded());
            showEmpty("load-failed");
            return;
        }
        library.watch({ onAdded: openAdded, onRejectedKey: forgetKey });
        character.keepOnly(await library.fill(mine.signal, list));
        if (picker.isEmpty()) showNoCharacters();
        else if (isFirst ? !isAtTool() : document.body.dataset.screen === "character" && !picker.openedCharacter()) goTo(history.state);
        else if (document.body.dataset.screen === "picker") looks.show(picker);
        else if (["weekly-boss", "enhancement", "listing", "dummy-damage"].includes(document.body.dataset.screen)) toolScreens[document.body.dataset.screen].module?.show();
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

/** 계정에 캐릭터가 없어도 닉네임으로 추가할 수 있다. */
function showNoCharacters() {
    character.close();
    picker.clear();
    element("no-characters").append(library.form);
    showEmpty("no-characters");
}

/** 찾는 사이에 다른 화면으로 옮겨 갔으면 그대로 둔다. */
function openAdded(added) {
    if (["picker", "no-characters"].includes(document.body.dataset.screen)) openCharacter(added);
}

async function fillLooks() {
    libraryError.textContent = "";
    try {
        await looks.toggle(picker);
    } catch (error) {
        if (error.isKeyRejected) forgetKey(error.message);
        else libraryError.textContent = messageOf(error);
    }
}

/** 캐릭터 목록에서 고른 것과 추가한 캐릭터, 도구와 일정에 남긴 것, 날짜별 기록은 남긴다. */
function forgetKey(reason = "") {
    syncing?.abort();
    syncing = undefined;
    removeKey();
    character?.close();
    looks?.forget();
    library?.forget();
    picker.clear();
    for (const { module } of Object.values(toolScreens)) module?.clear();
    history.replaceState(null, "");
    syncButton.disabled = true;
    libraryError.textContent = "";
    keyError.textContent = reason;
    show("key-setup");
    input.focus();
}

/** 키를 지우라고 했을 때. 즐겨찾기와 숨긴 캐릭터 말고는 모두 지운다. 채우던 것을 멈춘 뒤에 지워야 다시 쌓이지 않아, 다른 창에서 지웠어도 창마다 한 번 더 지운다. */
async function forgetAll(reason) {
    forgetKey(reason);
    picker.forgetToolChoices();
    try {
        for (const name of ["added", "dummies", "schedule-filter", "potions"]) localStorage.removeItem(name);
    } catch {
        // 막힌 저장소에는 둔 적이 없다.
    }
    try {
        await (await import("./days.js")).clearDays();
    } catch {
        keyError.textContent = "날짜별 기록을 지우지 못했습니다. 키를 다시 넣고 한 번 더 지워 주세요.";
    }
}

/** 한 창에서 지우면 같은 키를 둔 다른 창에서도 지운다. 저장소를 막은 브라우저는 통로도 막을 수 있어 키를 저장한 뒤에 연다. */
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
enterButton.addEventListener("click", () => {
    // 키를 넣은 뒤에는 처음 열 때처럼 대표 캐릭터로 가게 자리를 비워 둔다.
    history.pushState(null, "");
    show("key-setup");
    input.focus();
});
element("to-tools").addEventListener("click", () => {
    toolsTitle.scrollIntoView();
    toolsTitle.focus({ preventScroll: true });
});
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
    else if (picker.isEmpty()) {
        showNoCharacters();
        library.form.elements[0].focus();
    }
    // 숨긴 캐릭터를 펼치거나 다시 보이면 놓인 카드가 바뀐다.
    else looks.show(picker);
});
for (const button of [syncButton, ...document.querySelectorAll("[data-action=sync]")]) button.addEventListener("click", () => {
    if (syncButton.ariaDisabled) return;
    sync();
    // 안내의 버튼은 누르면 사라져 같은 일을 하는 위의 버튼으로 초점을 옮긴다.
    if (!button.checkVisibility()) syncButton.focus();
});

/** 30일이 지난 날짜별 기록은 키가 없어도 지운다. 둔 적이 없으면 모듈을 받지 않는다. */
async function dropOldDays() {
    if ((await indexedDB.databases()).length > 0) await (await import("./days.js")).dropExpired();
}

// 다른 창에서 다시 보이게 한 캐릭터는 picker.js 가 이미 카드로 놓았다.
window.addEventListener("storage", ({ key }) => {
    if (key === "choices" && document.body.dataset.screen === "picker") looks.show(picker);
});

window.addEventListener("popstate", ({ state }) => goTo(state));

// 보던 자리는 화면마다 스스로 되돌린다.
history.scrollRestoration = "manual";
document.body.dataset.ready = "";
allowSaving();
// 저장소가 막혔으면 지울 것도 없다. 남은 것이 있어도 읽을 때 한 번 더 거른다.
dropOldDays().catch(() => {});
if (hasKey()) {
    sync();
    if (history.state?.screen in toolScreens) openTool(history.state.screen);
} else {
    // 확장 프로그램처럼 남의 스크립트가 낸 오류로 뜬 load-failed 도 치운다.
    goTo(history.state);
}
