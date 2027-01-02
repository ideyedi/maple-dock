import { callNexon, callRoute, canLookUp, dropKey, hasKey, isUsable, labelOfKey, messageOf, notLoaded, rememberKey, removeKey, saveKey, usedToday } from "./nexon.js";
import * as picker from "./picker.js";

const element = id => document.getElementById(id);
const lookupForm = element("lookup-form");
const [nickname, lookupButton] = lookupForm.elements;
const lookupError = lookupForm.querySelector(".error");
const syncButton = element("sync");
const enterButton = element("enter-key");
const toolsButton = element("to-tools");
const settingsButton = element("open-settings");
const libraryError = element("library-error");
const keyDialog = element("key-dialog");
/** 키가 없으면 글이 달라지는 자리. */
const variants = [...document.querySelectorAll("[data-without-key]")].map(part => ({ part, withKey: part.textContent, withoutKey: part.dataset.withoutKey }));
const screens = ["key-setup", "load-failed", "loading", "offline", "list-failed", "no-characters", "picker", "character", "news", "weekly-boss", "enhancement", "compare", "dummy-damage", "listing"].map(element);

/** 도구의 화면. 모듈은 처음 열 때 받아 module 에 둔다. needsList 는 캐릭터 목록이, needsKey 는 내 키가 있어야 쓰는가다. */
const toolScreens = {
    news: { button: element("open-news"), load: () => import("./news.js"), needsList: false },
    "weekly-boss": { button: element("open-weekly-boss"), load: () => import("./weekly-boss.js"), needsList: true, needsKey: true },
    enhancement: { button: element("open-enhancement"), load: () => import("./enhancement.js"), needsList: false, needsKey: true },
    listing: { button: element("open-listing"), load: () => import("./listing.js"), needsList: false },
    compare: { button: element("open-compare"), load: () => import("./compare.js"), needsList: true },
    "dummy-damage": { button: element("open-dummy-damage"), load: () => import("./dummy-damage.js"), needsList: true },
};

/** 첫 화면에는 쓰지 않는 모듈. 키가 있거나 닉네임으로 찾을 때 받는다. */
let character, library, looks;
/** 받는 중인 캐릭터 목록. 새로 부르면 앞의 것을 버린다. */
let syncing;
/** 목록이 없는 동안 고르기 대신 보일 화면. */
let emptyScreen = "key-setup";
/** 마지막으로 열기 시작한 캐릭터. 다시 찾는 사이에 다른 것을 열었는지 견준다. */
let opening;
/** 키 창을 띄운 버튼. 키를 바꾸는 중이면 없다. */
let asking;
/** 키 창에서 확인하는 중인 새 키. { putBack, closing } */
let changing;
/** 키나 저장한 것을 지운 것을 다른 창과 알리는 통로. 막힌 브라우저에는 없다. */
let removals;

// 서체는 주소의 지문을 서버만 알아 CSS 대신 여기서 알린다. 그 글자가 화면에 나올 때 받는다.
document.fonts.add(new FontFace("Maplestory", `url("${document.body.dataset.font}")`, { weight: "700", display: "swap" }));

/** 목록을 처음부터 놓는가. 키가 거절된 뒤에는 첫 화면 뒤에 추가한 캐릭터가 놓여 있어도, 첫 화면의 버튼으로 넣은 키면 처음부터다. */
const isStarting = () => picker.isEmpty() || keyDialog.open && asking?.id === "open-key";

/** 내 키가 있어야 쓰는 도구를 키 없이 여는가. 제목과 키를 넣으라는 안내만 보인다. */
const isLocked = name => toolScreens[name]?.needsKey && callRoute() === "lookup";

/** 캐릭터 목록이 없어도 보이는 도구를 보고 있는가. */
const isAtTool = () => toolScreens[document.body.dataset.screen]?.needsList === false || isLocked(document.body.dataset.screen);

/** 닉네임으로 추가한 캐릭터가 저장돼 있는가. library.js 를 받기 전에 본다. */
function hasAdded() {
    try {
        return (localStorage.getItem("added") ?? "[]") !== "[]";
    } catch {
        return false;
    }
}

function show(id) {
    for (const screen of screens) screen.hidden = screen.id !== id;
    document.body.dataset.screen = id;
    if (id !== "picker") looks?.stop();
    if (id !== "key-setup") lookupError.textContent = "";
    openTools(false);
    matchKey();
    for (const [name, { button }] of Object.entries(toolScreens)) button.ariaCurrent = name === id ? "true" : null;
    window.scrollTo(0, 0);
}

/** 키가 있고 없음에 따라 달라지는 것을 맞춘다. */
function matchKey() {
    const isSetup = document.body.dataset.screen === "key-setup";
    // 키가 있어야 쓰는 도구는 app.css 가 이것으로 가린다. 처음에는 stored-key.js 가 붙인다.
    document.documentElement.classList.toggle("has-key", hasKey());
    for (const { part, withKey, withoutKey } of variants) part.textContent = hasKey() ? withKey : withoutKey;
    // 키가 없는 동안에는 불러오기 자리에 키를 넣는 버튼을 둔다.
    enterButton.hidden = hasKey() || isSetup;
    syncButton.hidden = !enterButton.hidden || callRoute() === "lookup";
}

/** 목록이 없어도 도구는 쓰므로, 그 화면이면 돌아올 때 보인다. */
function showEmpty(id) {
    emptyScreen = id;
    if (!isAtTool()) show(id);
}

/** 받지 못하면 undefined 다. 그사이 다른 화면으로 옮겨 갔을 수 있어 알리는 것은 부른 쪽이 한다. */
const load = module => module.catch(() => undefined);

/** 받지 못한 횟수. 실패한 주소는 다시 받지 않는 브라우저가 있어 주소에 붙인다. */
let misses = 0;
const importLoader = () => import(`./character-loader.js?${misses}`).catch(() => void misses++);

/** 캐릭터를 보는 데 쓰는 모듈과 모양을 받는다. 받지 못하면 거짓이다. */
async function loadCharacter() {
    removals ??= openRemovals();
    const loaded = await load(importLoader().then(loader => loader.load()));
    if (!loaded) return false;
    [character, library, looks] = loaded;
    library.watch({ onAdded: openAdded, onRejectedKey: rejectKey });
    return true;
}

/** 뒤로 가기와 새로고침으로 돌아올 자리를 브라우저의 기록에 적는다. 캐릭터는 이름표로만 적는다. 이날 보기(day)에서 날을 옮기는 것과 저절로 처음 연 화면은 새 자리가 아니다. */
function remember(place) {
    const { state } = history;
    // 키를 넣거나 지우면 같은 캐릭터라도 이름표가 바뀐다.
    const before = { ...state, label: picker.find(state?.label)?.label ?? state?.label };
    const isSame = ["screen", "label", "page"].every(name => before[name] === place[name]);
    if (!state && !(place.screen in toolScreens) || isSame && state.day && place.day) history.replaceState(place, "");
    else if (!isSame || state.day !== place.day) history.pushState(place, "");
}

/** 적어 둔 자리로 간다. 없으면 마지막에 본 즐겨찾기, 그것도 없으면 고르기다. 키도 기본 키도 없으면 키 없이 쓰는 도구 말고는 키 화면이다. */
function goTo(place) {
    // 지난 하루는 내 키로만 받는다. 키를 지운 뒤 뒤로 가기로 왔으면 최신 값을 보인다.
    if (place?.day && callRoute() === "lookup") {
        place = { ...place, day: undefined };
        history.replaceState(place, "");
    }
    const tool = toolScreens[place?.screen], canCall = callRoute() !== "none";
    if (tool && (canCall || "keyless" in tool.button.dataset)) {
        openTool(place.screen);
        return;
    }
    if (!canCall) {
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
    if (isLocked(name)) {
        show(name);
        picker.update();
        element(name).querySelector("h2").focus({ preventScroll: true });
        return;
    }
    // 목록이 오면 적어 둔 자리로 간다.
    if (tool.needsList && picker.isEmpty()) {
        show(emptyScreen);
        if (emptyScreen === "key-setup") {
            lookupError.textContent = `${tool.button.textContent}: 캐릭터를 먼저 찾아야 쓸 수 있습니다.`;
            nickname.focus();
        }
        return;
    }
    show(name);
    picker.update();
    tool.module ??= await load(tool.load());
    if (document.body.dataset.screen !== name) return;
    if (tool.module) tool.module.open({ onRejectedKey: rejectKey, onOpen: openCharacter });
    else show("load-failed");
}

/** isToBosses 는 일정을 보스가 보이는 자리로 여는가다. 키를 넣거나 지우기 전에 추가한 캐릭터면 닉네임으로 다시 찾은 뒤에 연다. */
async function openCharacter(chosen, page, day, isToBosses) {
    opening = chosen;
    if (!isUsable(chosen.ocid)) {
        const given = chosen, from = document.body.dataset.screen;
        const isWaiting = () => opening === given && document.body.dataset.screen === "loading";
        libraryError.textContent = "";
        show("loading");
        try {
            chosen = await library.renew(given);
        } catch (error) {
            if (!isWaiting()) return;
            if (error.isKeyRejected) {
                rejectKey(error.message);
                return;
            }
            if (from === "character" && character.isOpen()) show(from);
            else {
                // 열지 못한 자리는 고르기로 바꿔 적는다.
                if (history.state?.screen === "character") history.replaceState(null, "");
                openPicker();
            }
            libraryError.textContent = messageOf(error);
            return;
        }
        if (!isWaiting()) return;
    }
    show("character");
    picker.setActive(chosen);
    character.open(chosen, {
        page, day, isToBosses,
        received: [
            { basic: looks.basicOf(chosen), scheduler: toolScreens["weekly-boss"].module?.scheduleOf(chosen) },
            ...["dummy-damage", "compare"].map(name => toolScreens[name].module?.receivedOf(chosen) ?? {}),
        ],
        onPage: (page, day) => remember({ screen: "character", label: chosen.label, page, day }),
        onBasic: basic => {
            picker.setBasic(chosen, basic);
            looks.remember(chosen, basic);
        },
        // 받는 사이에 옮겨 간 화면은 받기 전의 것을 보이고 있다.
        onReceived: showChanged,
        onDummy: () => openTool("dummy-damage"),
        onRejectedKey: rejectKey,
    });
}

/** 계정의 캐릭터를 불러온다. 키가 없으면 추가한 캐릭터만 놓는다. 받아서 놓았으면 참이다. 키 창에서 넣은 키로 부르는 동안에는 창 뒤의 화면을 바꾸지 않고, 놓은 뒤에 보일 것도 키 창이 정한다. */
async function sync() {
    syncing?.abort();
    const mine = syncing = new AbortController();
    const isFirst = isStarting();
    syncButton.disabled = false;
    // disabled 로 끄면 키보드로 누른 자리를 잃는다.
    syncButton.ariaDisabled = "true";
    libraryError.textContent = "";
    if (isFirst && !keyDialog.open) showEmpty("loading");
    const loading = loadCharacter();
    try {
        const list = hasKey() ? await callNexon("character/list", mine.signal) : undefined;
        const isLoaded = await loading;
        if (syncing !== mine) return false;
        if (!isLoaded) {
            if (isAtTool()) libraryError.textContent = messageOf(notLoaded());
            showEmpty("load-failed");
            return false;
        }
        character.keepOnly(await library.fill(mine.signal, list));
        rememberKey();
        if (!keyDialog.open) showFilled(isFirst);
        return true;
    } catch (error) {
        if (syncing !== mine) return false;
        if (error.isKeyRejected) {
            rejectKey(error.message);
            return false;
        }
        if (!isFirst || error.isOffline || isAtTool()) libraryError.textContent = messageOf(error);
        if (isFirst) {
            // 다시 받을 때도 처음부터 놓는다.
            picker.clear();
            element("list-failed").querySelector("p").textContent = messageOf(error);
            showEmpty(error.isOffline ? "offline" : "list-failed");
        }
        return false;
    } finally {
        if (syncing === mine) syncButton.ariaDisabled = null;
    }
}

/** 부르던 것을 끊는다. 끊긴 sync 는 버튼을 되돌리지 않는다. */
function stopSyncing() {
    syncing?.abort();
    syncing = undefined;
    syncButton.ariaDisabled = null;
}

/** 목록을 놓은 뒤. 처음이면(isFirst) 보던 자리나 즐겨찾기를 열고, 다시 부른 것이면 보던 화면을 그대로 둔다. */
function showFilled(isFirst) {
    if (picker.isEmpty()) showNoCharacters();
    else if (isFirst ? !isAtTool() : document.body.dataset.screen === "character" && !character.isOpen()) goTo(history.state);
    else showChanged();
}

/** 목록이나 받아 둔 것이 바뀌었을 때 보이는 화면을 맞춘다. 넥슨은 부르지 않는다. */
function showChanged() {
    const { screen } = document.body.dataset;
    if (screen === "picker") looks.show(picker);
    else if (["weekly-boss", "enhancement", "compare", "listing", "dummy-damage"].includes(screen)) toolScreens[screen].module?.show();
}

/** 계정에 캐릭터가 없어도 닉네임으로 추가할 수 있다. 키가 없으면 첫 화면의 칸으로 찾는다. */
function showNoCharacters() {
    character.close();
    picker.clear();
    if (hasKey()) element("no-characters").append(library.form);
    showEmpty(hasKey() ? "no-characters" : "key-setup");
}

/** basic 은 찾으면서 받은 기본 정보이고, 이미 목록에 있어 받지 않았으면 없다. 찾는 사이에 다른 화면으로 옮겨 갔으면 그대로 둔다. */
function openAdded(added, basic) {
    if (basic) looks.keep(added, basic);
    const { screen } = document.body.dataset;
    if (!["picker", "no-characters", "key-setup"].includes(screen)) return;
    // 첫 화면에서 찾았으면 뒤로 가기가 사이트를 떠나지 않고 고르기로 간다.
    if (screen === "key-setup" && !history.state) history.replaceState({ screen: "picker" }, "");
    openCharacter(added);
}

/** 첫 화면에서 닉네임으로 찾는다. 모듈은 대개 받아 두었다. */
async function lookUp() {
    if (lookupButton.ariaDisabled) return;
    if (!nickname.value.trim()) {
        nickname.focus();
        return;
    }
    const title = lookupButton.textContent;
    lookupError.textContent = "";
    lookupButton.ariaDisabled = "true";
    lookupButton.textContent = "찾는 중";
    const isLoaded = await loadCharacter();
    lookupButton.ariaDisabled = null;
    lookupButton.textContent = title;
    if (isLoaded) library.find(lookupForm);
    else lookupError.textContent = messageOf(notLoaded());
}

async function fillLooks() {
    libraryError.textContent = "";
    try {
        await looks.toggle(picker);
    } catch (error) {
        if (error.isKeyRejected) rejectKey(error.message);
        else libraryError.textContent = messageOf(error);
    }
}

/** 캐릭터 목록에서 고른 것과 추가한 캐릭터, 도구와 일정에 남긴 것, 날짜별 기록은 남긴다. */
function forgetKey() {
    // 다른 창에서 지웠으면 키 창이 떠 있을 수 있다.
    keyDialog.close();
    stopSyncing();
    removeKey();
    character?.close();
    looks?.forget();
    library?.forget();
    picker.clear();
    for (const { module } of Object.values(toolScreens)) module?.clear();
    history.replaceState(null, "");
    emptyScreen = "key-setup";
    syncButton.disabled = true;
    for (const error of [libraryError, lookupError, setupForm.error]) error.textContent = "";
    show("key-setup");
    (canLookUp() ? nickname : setupForm.input).focus();
}

/** 넥슨이 키를 거절했을 때. 키 없이도 볼 수 있으면 첫 화면에 키 창을 띄워 까닭을 적고, 추가한 캐릭터를 다시 놓아 키를 넣지 않고 돌아갈 수 있게 한다. 키 창에서 넣은 키면 보던 화면은 둔다. */
function rejectKey(reason) {
    // 바꿀 키를 확인하는 동안의 거절은 changeKey 가 알린다.
    if (isChangingKey()) return;
    const isChecking = keyDialog.open;
    if (isChecking) {
        removeKey();
        dialogForm.clear();
    } else {
        forgetKey();
        if (!canLookUp()) {
            setupForm.tell(reason);
            return;
        }
        askForKey(element("open-key"));
        reason = `저장한 키를 넥슨이 거절했습니다. ${reason}`;
    }
    dialogForm.input.focus();
    dialogForm.tell(reason);
    placeAdded();
}

/** 키가 거절된 뒤 추가한 캐릭터를 다시 놓는다. 놓는 중에 새 키를 넣으면 끊겨, 그 키를 쓰지 않게 되면 또 부른다. */
async function placeAdded() {
    if (emptyScreen !== "key-setup" || !picker.isEmpty() || !hasAdded()) return;
    const { signal } = syncing = new AbortController();
    // 놓지 못해도 새로 열면 보인다.
    if (await loadCharacter() && !signal.aborted) library.fill(signal).catch(() => {});
}

/** 키나 저장한 것을 지우라고 했을 때. 키를 지울 때는 즐겨찾기와 숨긴 캐릭터 말고 모두, 키 없이 저장한 것을 지울 때(isEverything)는 그것까지 지운다. 채우던 것을 멈춘 뒤에 지워야 다시 쌓이지 않아, 다른 창에서 지웠어도 창마다 한 번 더 지운다. */
async function forgetAll(isEverything, reason = "") {
    forgetKey();
    const error = canLookUp() ? lookupError : setupForm.error;
    error.textContent = reason;
    if (isEverything) picker.forgetChoices();
    else picker.forgetToolChoices();
    try {
        for (const name of ["added", "dummies", "schedule-filter", "potions", "news-seen", ...isEverything ? ["calls"] : []]) localStorage.removeItem(name);
    } catch {
        // 막힌 저장소에는 둔 적이 없다.
    }
    try {
        await (await import("./days.js")).clearDays();
    } catch {
        error.textContent = `날짜별 기록을 지우지 못했습니다. ${canLookUp() ? "설정에서 한 번 더 지워" : "키를 다시 넣고 한 번 더 지워"} 주세요.`;
    }
}

/** 한 창에서 지우면 같은 키를 둔 다른 창과 키 없이 보던 창에서도 지운다. 키 없이 지운 것은 이름표 없이 알린다. 저장소를 막은 브라우저는 통로도 막을 수 있다. */
function openRemovals() {
    let channel;
    try {
        channel = new BroadcastChannel("removed-keys");
    } catch {
        return undefined;
    }
    channel.addEventListener("message", async ({ data }) => {
        const isEverything = data === undefined;
        if (hasKey() ? data !== await labelOfKey() : !canLookUp()) return;
        forgetAll(isEverything, isEverything ? "다른 창에서 저장한 것을 지웠습니다." : "다른 창에서 키를 지웠습니다.");
    });
    return channel;
}

/** 휴대폰에서 도구를 펼치거나 접는다. */
const openTools = isOpen => toolsButton.ariaExpanded = isOpen;

/** 데스크톱의 설정처럼 버튼 자리에서 한 번 더 묻는다. 창을 닫으면 접는다. */
function askToForget(isAsking) {
    element("forget-key").hidden = isAsking;
    element("forget-confirm").hidden = !isAsking;
}

/** 키를 저장하는 폼(KeyForm.razor). 키 화면과 키 창이 함께 쓴다. */
function watchKeyForm(id, onSaved) {
    const [input, button, error] = [id, `save-${id}`, `${id}-error`].map(element);
    const allowSaving = () => button.disabled = input.value === "";
    // 낮은 화면과 큰 글자에서는 칸 아래의 까닭이 창 밖에 있다.
    const tell = reason => {
        error.textContent = reason;
        error.scrollIntoView({ block: "nearest" });
    };
    input.addEventListener("input", allowSaving);
    input.form.addEventListener("submit", event => {
        event.preventDefault();
        if (button.ariaDisabled) return;
        error.textContent = "";
        let putBack;
        try {
            putBack = saveKey(input.value);
        } catch (failure) {
            tell(messageOf(failure));
            return;
        }
        onSaved(putBack);
    });
    const clear = () => {
        input.value = "";
        error.textContent = "";
        allowSaving();
    };
    allowSaving();
    return { input, button, error, tell, clear };
}

const setupForm = watchKeyForm("key", () => {
    setupForm.clear();
    sync();
});

/** 확인하는 동안에는 칸을 비우지 않는다. 비우면 저장 버튼이 꺼져 누른 자리를 잃는다. 창이 닫히거나 키가 거절되면 비운다. */
const dialogForm = watchKeyForm("dialog-key", async putBack => {
    if (isChangingKey()) {
        changeKey(putBack);
        return;
    }
    const isFirst = isStarting(), { button } = dialogForm, title = button.textContent;
    button.ariaDisabled = "true";
    button.textContent = "확인하는 중";
    const isFilled = await sync();
    button.ariaDisabled = null;
    button.textContent = title;
    // 거절됐거나, 그사이 창을 닫았다.
    if (!hasKey()) return;
    matchKey();
    const pressed = asking;
    asking = undefined;
    keyDialog.close();
    const { screen } = document.body.dataset, opened = picker.openedCharacter(), wasOpen = !isFirst && screen === "character";
    if (isFilled && picker.isEmpty()) showFilled(isFirst);
    // 넥슨을 부르는 도구는 다시 연다. 안내만 보였거나 한도에 걸려 있었을 수 있다.
    if (["news", "weekly-boss", "enhancement"].includes(screen)) openTool(screen);
    // 보던 캐릭터도 다시 연다. 안내만 보이던 탭을 받고, 계정의 캐릭터가 되었으면 일정이 나와야 한다. 캐릭터 화면의 버튼으로 넣었으면 목록이 없어도 내 키로 받는다.
    else if (opened && wasOpen && (isFilled || pressed.closest("#character"))) openCharacter(opened);
    else if (isFilled) showFilled(isFirst);
});

const isChangingKey = () => keyDialog.open && keyDialog.classList.contains("changing");

/** 새 키를 넥슨이 받아 주면 기억하고 화면을 새로 연다. 앞의 키로 받아 둔 것이 섞이지 않고, 이 브라우저에 저장한 것은 남는다. 아니면 앞의 키를 그대로 쓴다. */
async function changeKey(putBack) {
    const { button } = dialogForm, title = button.textContent, mine = changing = { putBack, closing: new AbortController() };
    button.ariaDisabled = "true";
    button.textContent = "확인하는 중";
    try {
        await callNexon("character/list", mine.closing.signal);
        if (changing !== mine) return;
        rememberKey();
        location.reload();
    } catch (error) {
        if (changing !== mine) return;
        changing = undefined;
        putBack();
        dialogForm.tell(messageOf(error));
    } finally {
        if (changing !== mine) {
            button.ariaDisabled = null;
            button.textContent = title;
        }
    }
}

/** 확인하던 중에 창을 닫았으면 넣은 키를 쓰지 않는다. */
function dropUnchecked() {
    if (changing) {
        const { putBack, closing } = changing;
        changing = undefined;
        putBack();
        closing.abort();
        return;
    }
    if (!asking || !hasKey()) return;
    stopSyncing();
    dropKey();
    placeAdded();
}

/** 키 창을 띄운다. 키가 있으면 바꾸는 창이다. 설정(isSettings)으로 열면 지우는 버튼도 보인다. 닫으면 브라우저가 초점을 누른 버튼으로 되돌린다. Safari 는 눌러도 초점을 주지 않아 먼저 옮긴다. */
function askForKey(button, isSettings = false) {
    const isChange = hasKey();
    asking = isChange ? undefined : button;
    keyDialog.classList.toggle("changing", isChange);
    keyDialog.classList.toggle("settings", isSettings);
    element("key-dialog-title").textContent = isSettings ? "설정" : "내 API 키 넣기";
    element("key-dialog-part").textContent = isChange ? "API 키 바꾸기" : "내 API 키 넣기";
    if (isChange) labelOfKey().then(() => element("calls-today").textContent = `지금 키로 오늘 이 브라우저에서 넥슨을 ${usedToday().toLocaleString("ko")}번 불렀습니다`);
    button.focus({ preventScroll: true });
    keyDialog.showModal();
    // 브라우저는 앞에서 밀어 둔 자리를 되살린다.
    keyDialog.scrollTop = 0;
    // 낮은 화면에서는 칸으로 옮기면 발급 순서가 밀려 올라간다.
    if (keyDialog.scrollHeight <= keyDialog.clientHeight) dialogForm.input.focus();
}

lookupForm.addEventListener("submit", event => {
    event.preventDefault();
    lookUp();
});
// 키 창은 이 버튼들로만 띄운다. 고르기와 기본 키 없는 서버의 #enter-key 도 제 클릭을 들어, 그보다 먼저 듣는다.
document.addEventListener("click", event => {
    // 탭이 보던 자리로 밀기 전에 접는다.
    if (!keyDialog.open && !event.target.closest("#tools, #to-tools")) openTools(false);
    const button = event.target.closest("[data-action=ask-key]");
    if (!button || callRoute() !== "lookup") return;
    event.stopPropagation();
    askForKey(button);
}, { capture: true });
settingsButton.addEventListener("click", () => askForKey(settingsButton, true));
element("close-key-dialog").addEventListener("click", () => keyDialog.close());
keyDialog.addEventListener("close", () => {
    askToForget(false);
    dialogForm.clear();
    dropUnchecked();
    character?.matchKey();
    if (document.activeElement.checkVisibility() && document.activeElement !== document.body) return;
    // 누른 버튼이 사라졌다. 닉네임을 찾던 중이면 창 뒤에서 캐릭터가 열리고, 뒤로 가기로 닫으면 첫 화면일 수 있다.
    const { screen } = document.body.dataset;
    (screen === "picker" ? element("world-title") : screen === "key-setup" ? element("open-key") : hasKey() ? syncButton : enterButton).focus({ preventScroll: true });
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
    removals ??= openRemovals();
    // 이름표는 지우기 전의 키로 만든다.
    labelOfKey().then(label => removals?.postMessage(label));
    forgetAll(!hasKey());
});
for (const [name, { button }] of Object.entries(toolScreens)) button.addEventListener("click", () => openTool(name));
// 기본 키도 없는 서버에서만 여기까지 온다. 있으면 키 창이 뜬다.
enterButton.addEventListener("click", () => {
    // 키를 넣은 뒤에는 처음 열 때처럼 대표 캐릭터로 가게 자리를 비워 둔다.
    history.pushState(null, "");
    show("key-setup");
    setupForm.input.focus();
});
toolsButton.addEventListener("click", () => openTools(toolsButton.ariaExpanded !== "true"));
document.addEventListener("keydown", ({ key }) => {
    if (key !== "Escape" || toolsButton.ariaExpanded !== "true" || keyDialog.open) return;
    openTools(false);
    toolsButton.focus();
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
        (hasKey() ? library.form.elements[0] : nickname).focus();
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

window.addEventListener("popstate", ({ state }) => {
    // 창이 닫혔다는 것은 조금 뒤에 알려 와, 넣던 키를 먼저 버린다.
    if (keyDialog.open) {
        dropUnchecked();
        keyDialog.close();
    }
    goTo(state);
});

// 보던 자리는 화면마다 스스로 되돌린다.
history.scrollRestoration = "manual";
document.body.dataset.ready = "";
// 저장소가 막혔으면 지울 것도 없다. 남은 것이 있어도 읽을 때 한 번 더 거른다.
dropOldDays().catch(() => {});
if (hasKey() || canLookUp() && hasAdded()) {
    sync();
    if (history.state?.screen in toolScreens) openTool(history.state.screen);
} else {
    // 확장 프로그램처럼 남의 스크립트가 낸 오류로 뜬 load-failed 도 치운다.
    goTo(history.state);
}
// 닉네임을 넣는 동안 받아 두어 찾을 때 기다리지 않는다. 위에서 도구를 열다 저절로 옮긴 초점은 세지 않게 맨 끝에서 듣는다.
for (const name of ["focus", "input"]) nickname.addEventListener(name, importLoader, { once: true });
