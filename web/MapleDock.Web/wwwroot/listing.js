// 매물 추옵 계산 화면. 캡처를 붙여넣으면 capture.js 가 읽은 값을 칸에 채우고, 급은 서버(ListingGrade.razor)가 센다.
import { render } from "./fragments.js";
import { messageOf } from "./nexon.js";
import * as picker from "./picker.js";
import { fieldsOf, noteOf } from "./tooltip.js";

/** 숫자를 치는 동안 서버를 부르지 않는다. */
const PAUSE = 250;
const NO_IMAGE = "클립보드에 그림이 없습니다. 장비 설명 창을 캡처해 복사한 뒤 다시 붙여넣어 주세요.";

/** 키보드가 없는 기기에는 Ctrl+V 를 알리지 않는다. */
const isTouch = () => matchMedia("(hover: none)").matches;

const screen = document.getElementById("listing");
const find = selector => screen.querySelector(selector);
const [status, result, canvas, file, form] = [".listing-status", ".listing-result", "canvas", "input[type=file]", "form"].map(find);
const inputs = [...form.querySelectorAll("input")];
const mains = [...form.querySelectorAll("[data-main]")];

/** 고른 주스탯의 버튼. 그 직업이 쓰는 공격력도 적혀 있다. */
let main = mains[0];
let kind = "gear";
/** 캡처에서 읽은 것. 주스탯을 바꾸면 여기서 다시 고른다. */
let found;
/** 캡처를 넣은 뒤로 사람이 고친 칸의 이름. 주스탯을 바꿔도 덮지 않는다. */
const edited = new Set();
/** 주스탯을 맞춘 캐릭터의 이름표. */
let followed;
let reading, grading, timer;

export function open() {
    if (isTouch()) find("[aria-label=캡처] span").textContent = "붙여넣기를 누르거나 캡처를 고르세요.";
    show();
    find("h2").focus({ preventScroll: true });
}

/** 보던 캐릭터가 바뀌었으면 주스탯을 그 직업에 맞춘다. 셀 기준이 없는 직업이면 고른 것을 둔다. */
export function show() {
    const character = picker.activeCharacter();
    if (!character || character.label === followed) return;
    followed = character.label;
    const next = mains.find(button => button.dataset.main === character.main);
    if (next && next !== main) follow(next);
}

/** 키를 지웠을 때. */
export function clear() {
    reading?.abort();
    main = mains[0];
    kind = "gear";
    followed = undefined;
    forget();
    status.textContent = "";
    update();
}

/** 앞에 읽거나 적은 것을 비운다. */
function forget() {
    found = undefined;
    edited.clear();
    clearTimeout(timer);
    grading?.abort();
    result.replaceChildren();
    canvas.hidden = true;
    for (const input of inputs) input.value = "";
    mark([]);
}

function update() {
    for (const button of mains) button.ariaPressed = button === main;
    for (const button of form.querySelectorAll("[data-kind]")) button.ariaPressed = button.dataset.kind === kind;
    for (const part of form.querySelectorAll("[data-for]")) part.hidden = part.dataset.for !== kind;
    for (const name of form.querySelectorAll("[data-main-name]")) name.textContent = main.textContent;
    for (const name of form.querySelectorAll("label [data-attack-name]")) name.textContent = main.dataset.attackName;
}

/** 주스탯을 바꾼다. 읽어 둔 캡처가 있으면 사람이 고친 칸만 두고 그 주스탯의 값으로 다시 채운다. */
function follow(next) {
    main = next;
    update();
    if (found) fill();
    else grade(0);
}

function mark(names) {
    for (const input of inputs) input.toggleAttribute("data-doubt", names.includes(input.dataset.name));
}

function fill() {
    const { kind: foundKind, values, ...rest } = fieldsOf(found, main.dataset.main, main.dataset.attack);
    // 고친 칸이 보이지 않게 되지는 않는다.
    if (!usedInputs().some(input => edited.has(input.dataset.name))) kind = foundKind;
    update();
    // 다른 종류로 읽었던 값은 새 주스탯의 것이 아니라 비운다.
    for (const input of inputs) if (!edited.has(input.dataset.name)) input.value = values[input.dataset.name] ?? "";
    const notes = Object.fromEntries(Object.entries(rest).map(([note, names]) => [note, names.filter(name => !edited.has(name))]));
    mark([...notes.doubts, ...notes.unread]);
    status.textContent = kind === foundKind ? noteOf(notes, found.unnamed, labels()) : "";
    grade(0);
}

const labels = () => Object.fromEntries(inputs.map(input => [input.dataset.name, input.labels[0].textContent.replace("%", "").trim()]));

/** 고른 장비 종류의 칸. */
const usedInputs = () => inputs.filter(input => input.closest("[data-for]").dataset.for === kind);

/** 칸의 숫자로 급을 다시 센다. */
function grade(pause = PAUSE) {
    clearTimeout(timer);
    grading?.abort();
    const used = usedInputs();
    if (used.every(input => !input.value.trim())) {
        result.replaceChildren();
        return;
    }
    const wrong = used.find(input => !/^\d*$/.test(input.value.trim()));
    if (wrong) {
        result.textContent = `${labels()[wrong.dataset.name]} 칸에는 숫자만 적어 주세요.`;
        return;
    }
    // 비운 칸은 0 이지만, 추가옵션이 없다고 적은 것과 가리게 보내지 않는다.
    const numbers = Object.fromEntries(used.filter(input => input.value.trim()).map(({ dataset: { name }, value }) => [name === "allStat" ? "all-stat" : name, Number(value)]));
    const { signal } = grading = new AbortController();
    timer = setTimeout(async () => {
        try {
            const content = await render("listing", JSON.stringify({ main: main.dataset.main, "is-weapon": kind === "weapon", ...numbers }), signal);
            if (!signal.aborted) result.replaceChildren(content);
        } catch (error) {
            if (!signal.aborted) result.textContent = messageOf(error);
        }
    }, pause);
}

async function read(image) {
    reading?.abort();
    const { signal } = reading = new AbortController();
    forget();
    status.textContent = "캡처를 읽는 중입니다. 처음에는 인식기를 받느라 조금 더 걸립니다.";
    form.ariaBusy = true;
    try {
        const picture = await createImageBitmap(image);
        if (signal.aborted) return;
        canvas.width = picture.width;
        canvas.height = picture.height;
        canvas.getContext("2d").drawImage(picture, 0, 0);
        canvas.hidden = false;
        const { readCapture } = await import("./capture.js");
        // 읽는 동안이나 읽은 뒤에 주스탯을 바꿔도 다시 읽지 않게 모두 읽는다.
        const wanted = new Set([...mains.flatMap(({ dataset }) => [dataset.main, dataset.attack]), "allStat"]);
        const read = await readCapture(picture, [...wanted], signal);
        if (signal.aborted) return;
        if (!Object.keys(read.options).length) {
            status.textContent = "캡처에서 옵션을 찾지 못했습니다. 장비 설명 창만 원래 크기로 캡처하거나 직접 적어 주세요.";
            return;
        }
        found = read;
        // 읽는 동안 다른 종류의 칸에 적은 것은 이 캡처를 고친 것이 아니다. 남기면 읽은 값이 가려진다.
        if (fieldsOf(found, main.dataset.main, main.dataset.attack).kind !== kind) edited.clear();
        fill();
    } catch {
        if (!signal.aborted) status.textContent = "캡처를 읽지 못했습니다. 그림 파일인지, 네트워크가 이어져 있는지 확인하거나 직접 적어 주세요.";
    } finally {
        if (reading.signal === signal) form.ariaBusy = null;
    }
}

/** 버튼으로 붙여넣는다. 브라우저가 클립보드를 읽어도 되는지 물을 수 있다. */
async function paste() {
    if (!navigator.clipboard?.read) {
        status.textContent = `이 브라우저에서는 붙여넣기 버튼을 쓸 수 없습니다. ${isTouch() ? "" : "Ctrl+V(Mac은 ⌘V)나 "}캡처 고르기를 써 주세요.`;
        return;
    }
    try {
        for (const item of await navigator.clipboard.read()) {
            const type = item.types.find(type => type.startsWith("image/"));
            if (type) {
                read(await item.getType(type));
                return;
            }
        }
        status.textContent = NO_IMAGE;
    } catch (error) {
        status.textContent = error.name === "NotAllowedError" ? `브라우저가 클립보드를 읽지 못하게 막았습니다. 이 사이트에 허용하거나 ${isTouch() ? "캡처 고르기를 써" : "Ctrl+V(Mac은 ⌘V)로 붙여넣어"} 주세요.` : NO_IMAGE;
    }
}

screen.addEventListener("click", event => {
    const button = event.target.closest("button");
    if (!button) return;
    if (button.dataset.act === "paste") paste();
    if (button.dataset.act === "pick") file.click();
    if (button.dataset.main) follow(button);
    if (button.dataset.kind && button.dataset.kind !== kind) {
        ({ kind } = button.dataset);
        // 앞의 안내는 바꾸기 전의 칸에 관한 것이다. 읽는 중이라는 말은 남긴다.
        if (!form.ariaBusy) status.textContent = "";
        update();
        grade(0);
    }
});
file.addEventListener("change", () => {
    if (file.files[0]) read(file.files[0]);
    // 같은 파일을 다시 골라도 알 수 있게 비운다.
    file.value = "";
});
form.addEventListener("input", event => {
    edited.add(event.target.dataset.name);
    event.target.removeAttribute("data-doubt");
    grade();
});
form.addEventListener("submit", event => event.preventDefault());
// 이 화면을 보고 있으면 초점이 어디에 있든 받는다. 칸에 글을 붙여넣는 것은 그대로 둔다.
document.addEventListener("paste", event => {
    if (screen.hidden) return;
    const image = [...event.clipboardData.files].find(({ type }) => type.startsWith("image/"));
    if (image) {
        event.preventDefault();
        read(image);
    } else if (!event.target.closest?.("input")) status.textContent = NO_IMAGE;
});
update();
