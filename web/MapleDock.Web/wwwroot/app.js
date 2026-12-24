import * as character from "./character.js";
import { labelOf } from "./choices.js";
import * as enhancement from "./enhancement.js";
import { render } from "./fragments.js";
import { callNexon, hasKey, messageOf, removeKey, saveKey } from "./nexon.js";
import * as picker from "./picker.js";

const element = id => document.getElementById(id);
const input = element("key");
const saveButton = element("save-key");
const keyError = element("key-error");
const syncButton = element("sync");
const tools = element("tools");
const openEnhancement = element("open-enhancement");
const libraryError = element("library-error");
const screens = ["key-setup", "loading", "offline", "list-failed", "no-characters", "picker", "character", "enhancement"].map(element);

/** 서버는 한동안 부르지 않으면 꺼진다. 이보다 오래 다른 탭에 있다 돌아오면 미리 깨운다. */
const AWAY = 5 * 60 * 1000;

/** 받는 중인 캐릭터 목록. 새로 부르면 앞의 것을 버린다. */
let syncing;
let leftAt;

// 서체는 주소의 지문을 서버만 알아 CSS 대신 여기서 알린다. 그 글자가 화면에 나올 때 받는다.
document.fonts.add(new FontFace("Maplestory", `url("${document.body.dataset.font}")`, { weight: "700", display: "swap" }));

const isAtEnhancement = () => document.body.dataset.screen === "enhancement";

function show(id) {
    for (const screen of screens) screen.hidden = screen.id !== id;
    document.body.dataset.screen = id;
    openEnhancement.ariaCurrent = isAtEnhancement() ? "true" : null;
    window.scrollTo(0, 0);
}

function openPicker(world) {
    show("picker");
    picker.showWorld(world);
}

function openCharacter(chosen) {
    show("character");
    picker.setActive(chosen);
    character.open(chosen, {
        onBasic: (name, level) => picker.setBasic(chosen, name, level),
        onLook: look => picker.setLook(chosen, look),
        onRejectedKey: forgetKey,
    });
}

/** 계정의 캐릭터를 불러온다. 처음이면 대표 캐릭터를 열고, 다시 부른 것이면 보던 화면을 그대로 둔다. 강화 통계는 목록이 없어도 쓰므로 처음이어도 그대로 둔다. */
async function sync() {
    syncing?.abort();
    const mine = syncing = new AbortController();
    const isFirst = picker.isEmpty();
    tools.hidden = false;
    syncButton.disabled = true;
    libraryError.textContent = "";
    if (isFirst && !isAtEnhancement()) show("loading");
    try {
        const { numbered, ocids } = withoutIdentifiers(await callNexon("character/list", mine.signal));
        const [content, labels] = await Promise.all([render("characters", numbered, mine.signal), Promise.all(ocids.map(labelOf))]);
        if (syncing !== mine) return;
        picker.fill(content, ocids, labels);
        character.keepOnly(ocids);
        if (picker.isEmpty()) {
            character.close();
            if (!isAtEnhancement()) show("no-characters");
        } else if (isFirst && !isAtEnhancement()) {
            const main = picker.mainCharacter();
            if (main) openCharacter(main);
            else openPicker();
        } else if (document.body.dataset.screen === "character" && !picker.openedCharacter()) openPicker();
    } catch (error) {
        if (syncing !== mine) return;
        if (error.isKeyRejected) {
            forgetKey(error.message);
            return;
        }
        if (isFirst && !error.isOffline && !isAtEnhancement()) {
            element("list-failed").querySelector("p").textContent = messageOf(error);
            show("list-failed");
        } else {
            libraryError.textContent = messageOf(error);
            if (isFirst && !isAtEnhancement()) show("offline");
        }
    }
    if (syncing === mine) syncButton.disabled = false;
}

/** ocid 에는 키의 뒷부분이 들어 있을 수 있다. 서버에는 번호로 바꿔 보내고 원래 값은 여기에만 둔다. 화면에 쓰지 않는 계정 식별자는 뺀다. */
function withoutIdentifiers(response) {
    const ocids = [];
    const numbered = JSON.stringify(JSON.parse(response), (name, value) =>
        name === "account_id" ? undefined : name === "ocid" && value ? String(ocids.push(value) - 1) : value);
    return { numbered, ocids };
}

/** 대표와 숨긴 캐릭터, 날짜별 기록은 남긴다. */
function forgetKey(reason = "") {
    syncing?.abort();
    syncing = undefined;
    removeKey();
    character.close();
    picker.clear();
    enhancement.clear();
    tools.hidden = true;
    askToForget(false);
    syncButton.disabled = true;
    libraryError.textContent = "";
    keyError.textContent = reason;
    show("key-setup");
    input.focus();
}

/** 데스크톱의 설정처럼 버튼 자리에서 한 번 더 묻는다. */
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
// 채우던 것을 멈춘 뒤에 지워야 다시 쌓이지 않는다.
element("remove-key").addEventListener("click", async () => {
    forgetKey();
    try {
        await (await import("./days.js")).clearDays();
    } catch {
        keyError.textContent = "날짜별 기록을 지우지 못했습니다. 키를 다시 넣고 한 번 더 지워 주세요.";
    }
});
openEnhancement.addEventListener("click", () => {
    show("enhancement");
    picker.update();
    enhancement.open({ onRejectedKey: forgetKey });
});
element("switcher").addEventListener("click", () => openPicker(picker.activeCharacter().world));
element("worlds").addEventListener("click", event => {
    const row = event.target.closest("[data-world]");
    if (row) openPicker(row.dataset.world);
});
element("picker").addEventListener("click", event => {
    const button = event.target.closest("[data-action]");
    const chosen = button && picker.press(button);
    if (chosen) openCharacter(chosen);
});
for (const button of [syncButton, ...document.querySelectorAll("[data-action=sync]")]) button.addEventListener("click", sync);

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

allowSaving();
// 저장소가 막혔으면 지울 것도 없다. 남은 것이 있어도 읽을 때 한 번 더 거른다.
dropOldDays().catch(() => {});
if (hasKey()) sync();
