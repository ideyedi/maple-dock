import { arrange, readChoices, saveChoices } from "./choices.js";

const element = id => document.getElementById(id);
const switcher = element("switcher");
const worldList = element("worlds");
const picker = element("picker");

const choices = readChoices();
/** 받아 둔 캐릭터 그림의 주소. 카드에 직업 그림 대신 보인다. */
const looks = new Map();
let characters = [];
let active;
let showsHidden = false;

export const isEmpty = () => characters.length === 0;

const isHidden = character => choices.hidden.has(character.label);

/** 저절로 열 대표 캐릭터. 정하지 않았거나 숨겼으면 없다. */
export const mainCharacter = () => characters.find(character => character.label === choices.main && !isHidden(character));

/** 이름표로 찾는다. 목록에서 사라졌으면 없다. */
export const find = label => characters.find(character => character.label === label);

/** 마지막으로 연 캐릭터. */
export const openedCharacter = () => find(active);

/** 사이드바 위에 보일 캐릭터. 고르기 화면에서는 데스크톱처럼 숨긴 캐릭터를 빼고 보던 캐릭터, 대표, 첫 캐릭터 차례로 찾는다. */
export function activeCharacter() {
    const opened = openedCharacter();
    if (opened && (picker.hidden || !isHidden(opened))) return opened;
    return mainCharacter() ?? characters.find(character => !isHidden(character));
}

/** 서버가 그린 월드 목록과 카드를 놓는다. 카드에는 번호가 적혀 있고, 그 자리의 ocid 와 이름표가 그 캐릭터의 것이다. */
export function fill(content, ocids, labels) {
    characters = [...content.querySelectorAll(".card")].map(card => {
        const { character, name, world, level } = card.dataset;
        return { ocid: ocids[character], label: labels[character], name, world, level: Number(level), card };
    });
    if (isEmpty()) {
        clear();
        return;
    }
    const scrolled = picker.querySelector(".scroll")?.scrollTop ?? 0;
    worldList.replaceChildren(content.querySelector("nav"));
    picker.replaceChildren(content.querySelector("section"));
    for (const character of characters) showLook(character);
    update();
    picker.querySelector(".scroll").scrollTop = scrolled;
}

export function clear() {
    characters = [];
    active = undefined;
    showsHidden = false;
    looks.clear();
    worldList.replaceChildren();
    picker.replaceChildren();
    update();
}

export function setActive(character) {
    active = character.label;
    update();
}

/** 새로 받은 이름과 레벨. 목록을 다시 불러오지 않아도 카드와 사이드바가 화면과 같게 한다. */
export function setBasic({ label }, { character_name: name, character_level: level }) {
    const character = characters.find(item => item.label === label);
    if (!character || character.name === name && character.level === level) return;
    const { card, world } = character;
    const pick = card.querySelector(".pick");
    pick.ariaLabel = `${name}, ${world} ${card.querySelector(".card-text .secondary").textContent}, 레벨 ${level}`;
    pick.querySelector("strong").textContent = name;
    pick.querySelector(".number").textContent = `Lv. ${level}`;
    Object.assign(character, { name, level });
    characters.sort((a, b) => b.level - a.level || (a.name < b.name ? -1 : 1));
    update();
}

/** 지금 놓인 카드의 캐릭터. 접어 둔 숨긴 캐릭터는 뺀다. */
export function placed() {
    const { shown, hidden } = arrange(characters, choices);
    return { shown, hidden: showsHidden ? hidden : [] };
}

/** 월드의 목록과 그 월드에 보이는 캐릭터. 이름이 비면 전체다. 고르기 화면의 월드는 바꾸지 않는다. */
export const arrangedIn = world => arrange(characters, { ...choices, world });

export const isWeeklyBossPicked = ({ label }) => choices.weeklyBoss.has(label);

/** 주간 보스에서 볼 캐릭터를 고르거나 뺀다. */
export function pickWeeklyBoss(targets, isPicked) {
    for (const { label } of targets) choices.weeklyBoss[isPicked ? "add" : "delete"](label);
    saveChoices(choices);
}

export const includesSoul = () => choices.includesSoul;

/** 강화 통계에서 소울 잠재능력의 이력도 받을지 고른다. */
export function setIncludesSoul(isIncluded) {
    choices.includesSoul = isIncluded;
    saveChoices(choices);
}

/** 키와 함께 지우는 것. 대표와 숨긴 캐릭터는 남긴다. */
export function forgetToolChoices() {
    choices.weeklyBoss.clear();
    choices.includesSoul = false;
    saveChoices(choices);
}

/** 카드에 보이는 캐릭터 그림의 주소. 직업 그림이면 없다. */
export const lookOf = ({ label }) => looks.get(label);

export function setLook({ label }, address) {
    looks.set(label, address);
    // 그사이 목록을 다시 불러왔으면 카드가 새것으로 바뀌어 있다.
    const current = find(label);
    if (current) showLook(current);
}

/** 월드를 펼친다. 정하지 않으면 골라 둔 월드다. */
export function showWorld(name = choices.world) {
    // 숨긴 캐릭터만 남은 월드는 줄이 없어 전체로 바뀐다.
    choices.world = arrange(characters, { ...choices, world: name }).chosen.name;
    saveChoices(choices);
    update();
    picker.querySelector(".scroll").scrollTop = 0;
    picker.querySelector("h2").focus({ preventScroll: true });
}

/** 뒤로 가기로 돌아왔을 때. 열었던 카드가 보이는 데까지 민다. */
export const focusOpened = () => openedCharacter()?.card.querySelector(".pick").focus();

/** 카드의 버튼을 눌렀을 때. 캐릭터를 골랐으면 그 캐릭터를 돌려준다. */
export function press(button) {
    const card = button.closest(".card");
    const character = characters.find(item => item.card === card);
    const next = card?.nextElementSibling ?? card?.previousElementSibling;
    switch (button.dataset.action) {
        case "pick":
            return character;
        case "main":
            choices.main = choices.main === character.label ? "" : character.label;
            break;
        case "hide":
            if (!choices.hidden.delete(character.label)) {
                choices.hidden.add(character.label);
                if (choices.main === character.label) choices.main = "";
            }
            break;
        case "toggle-hidden":
            showsHidden = !showsHidden;
            break;
    }
    saveChoices(choices);
    update();
    // 이어서 숨길 수 있게 그 자리에 온 카드로 초점을 옮긴다. 남은 카드가 없으면 펼치는 줄로, 그것도 없으면 누른 버튼에 둔다.
    const targets = button.dataset.action === "hide" ? [next?.querySelector(".hide"), picker.querySelector(".hidden-toggle"), button] : [button];
    targets.find(target => target?.checkVisibility()).focus({ preventScroll: true });
    return undefined;
}

/** 그림을 받는 버튼. left 는 그림을 모르는 카드의 수다. 받을 것이 없으면 숨기고, 초점이 있었으면 제목으로 옮긴다. */
export function showFilling(left, isFilling) {
    const button = picker.querySelector(".fill-looks");
    if (!button) return;
    const hadFocus = document.activeElement === button;
    button.hidden = left === 0;
    button.textContent = isFilling ? `멈추기 · ${left}명 남음` : `캐릭터 그림 채우기 · ${left}명`;
    if (hadFocus && button.hidden) picker.querySelector("h2").focus({ preventScroll: true });
}

function showLook({ label, card }) {
    if (!looks.has(label)) return;
    Object.assign(card.querySelector(".look"), { src: looks.get(label), hidden: false });
    card.querySelector(".job").hidden = true;
}

/** 보던 화면이 바뀌면 월드 줄의 선택 표시도 바뀐다. */
export function update() {
    const current = activeCharacter();
    updateSwitcher(current);
    if (isEmpty()) return;
    const focused = document.activeElement;
    // 휴대폰 폭에서는 이 칸 대신 문서를 민다.
    const scroll = picker.querySelector(".scroll");
    const [top, pageTop] = [scroll.scrollTop, window.scrollY];
    const { worlds, chosen, shown, hidden } = arrange(characters, choices);

    const rows = new Map([...worldList.querySelectorAll("[data-world]")].map(row => [row.dataset.world, row]));
    for (const row of rows.values()) row.parentElement.hidden = true;
    for (const { name, count } of worlds) {
        const row = rows.get(name);
        row.querySelector(".count").textContent = count;
        row.ariaLabel = `${row.querySelector(".row-title").textContent}, 캐릭터 ${count}명`;
        markCurrent(row, name === chosen.name && !picker.hidden);
        row.parentElement.hidden = false;
        row.parentElement.parentElement.append(row.parentElement);
    }

    const chosenRow = rows.get(chosen.name);
    showWorldIcon(picker.querySelector(".world-bar .world-icon"), chosenRow);
    picker.querySelector("h2").textContent = chosenRow.querySelector(".row-title").textContent;
    picker.querySelector(".world-count").textContent = `${chosen.count}명`;

    for (const character of characters) character.card.remove();
    picker.querySelector(".shown").append(...shown.map(character => character.card));
    const hiddenCards = picker.querySelector(".hidden-cards");
    hiddenCards.append(...hidden.map(character => character.card));
    hiddenCards.hidden = !showsHidden;
    const toggle = picker.querySelector(".hidden-toggle");
    toggle.hidden = hidden.length === 0;
    toggle.textContent = `숨긴 캐릭터 ${hidden.length}명 ${showsHidden ? "접기" : "펼치기"}`;

    for (const character of [...shown, ...hidden]) {
        const { label, name, card } = character;
        const isMain = label === choices.main;
        markCurrent(card, character === current);
        const star = card.querySelector(".star");
        star.textContent = isMain ? "★" : "☆";
        star.classList.toggle("main", isMain);
        star.title = isMain ? "대표 캐릭터 해제" : "대표 캐릭터로 설정";
        star.ariaLabel = `${name} ${star.title}`;
        const hide = card.querySelector(".hide");
        hide.textContent = isHidden(character) ? "다시 보이기" : "숨기기";
        hide.ariaLabel = `${name} ${hide.textContent}`;
    }
    // 카드를 다시 놓으면 초점과 보던 자리를 잃는다.
    if (picker.contains(focused)) focused.focus({ preventScroll: true });
    scroll.scrollTop = top;
    window.scrollTo(0, pageTop);
}

function updateSwitcher(character) {
    switcher.hidden = !character;
    if (!character) return;
    showWorldIcon(switcher.querySelector(".world-icon"), character.card);
    switcher.querySelector("strong").textContent = character.name;
    switcher.querySelector(".star").hidden = character.label !== choices.main;
    switcher.querySelector(".switcher-subtitle").textContent = `${character.world} · Lv.${character.level}`;
}

function markCurrent(item, isCurrent) {
    if (isCurrent) item.setAttribute("aria-current", "true");
    else item.removeAttribute("aria-current");
}

/** 모르는 월드에는 아이콘이 없다. */
function showWorldIcon(image, source) {
    const icon = source?.querySelector(".world-icon");
    image.hidden = !icon;
    if (icon) image.src = icon.src;
}

// 월드 줄은 위아래 화살표로도 옮겨 다니고 Enter 나 Space 로 연다.
worldList.addEventListener("keydown", event => {
    const rows = [...worldList.querySelectorAll("li:not([hidden]) > .row")];
    const at = rows.indexOf(document.activeElement);
    const next = { ArrowUp: Math.max(at - 1, 0), ArrowDown: Math.min(at + 1, rows.length - 1), Home: 0, End: rows.length - 1 }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    rows[next].focus();
});

// 다른 탭에서 바꾼 대표와 숨김을 따라간다. 그러지 않으면 여기서 저장할 때 지워진다. 보고 있는 월드는 탭마다 다르다.
window.addEventListener("storage", () => {
    Object.assign(choices, readChoices(), { world: choices.world });
    update();
});
