import { STORED, arrange, hiddenOf, moveChoices, readChoices, saveChoices } from "./choices.js";

const element = id => document.getElementById(id);
const switcher = element("switcher");
const worldList = element("worlds");
const picker = element("picker");

/** 주간 보스와 강화 통계도 제 것을 여기서 읽고, 바꾸면 saveChoices 로 남긴다. */
export const choices = readChoices();
/** 받아 둔 캐릭터 그림의 주소. 카드에 직업 그림 대신 보인다. */
const looks = new Map();
let characters = [];
/** 닉네임으로 추가한 캐릭터의 규칙(library.js). */
let added;
let active;
let showsHidden = false;

export const isEmpty = () => characters.length === 0;

const isHidden = ({ label }) => hiddenOf(characters, choices).has(label);

/** 저절로 열 캐릭터. 즐겨찾기 가운데 마지막에 본 것, 없으면 맨 앞의 것이다. 숨긴 것은 뺀다. */
export function mainCharacter() {
    const favorites = characters.filter(character => choices.favorites.has(character.label) && !isHidden(character));
    return favorites.find(({ label }) => label === choices.main) ?? favorites[0];
}

/** 이름표로 찾는다. 키를 넣거나 지워 이름표가 바뀐 캐릭터는 앞의 이름표로도 찾는다. 목록에서 사라졌으면 없다. */
export const find = label => characters.find(character => character.label === label) ?? characters.find(({ aliases }) => aliases.includes(label));

/** 마지막으로 연 캐릭터. */
export const openedCharacter = () => find(active);

/** 사이드바 위에 보일 캐릭터. 고르기 화면에서는 숨긴 것을 빼고 보던 캐릭터, 즐겨찾기, 첫 캐릭터 차례로 찾는다. */
export function activeCharacter() {
    const opened = openedCharacter();
    if (opened && (picker.hidden || !isHidden(opened))) return opened;
    return mainCharacter() ?? characters.find(character => !isHidden(character));
}

/** 서버가 그린 월드 목록과 카드를 놓는다. 카드의 번호로 ocid 와 이름표, 앞서 쓰던 이름표(given.aliases)를 찾고, given.from 번부터는 닉네임으로 추가한 캐릭터다. main 은 직업의 주스탯이고, 급을 셀 기준이 없으면 없다. */
export function fill(content, ocids, labels, given) {
    added = given;
    characters = [...content.querySelectorAll(".card")].map(card => {
        const { character, name, world, level, main } = card.dataset;
        return { ocid: ocids[character], label: labels[character], aliases: added.aliases[character], isAdded: character >= added.from, name, world, level: Number(level), main, card };
    });
    if (isEmpty()) {
        clear();
        return;
    }
    active = openedCharacter()?.label ?? active;
    // 하나라도 옮겼으면 저장한다.
    if (characters.map(({ aliases, label }) => aliases.map(alias => moveChoices(choices, alias, label)).some(Boolean)).some(Boolean)) saveChoices(choices);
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
    keepLast(active);
    update();
}

/** 즐겨찾기를 보면 다음에 그것을 연다. */
function keepLast(label) {
    if (!choices.favorites.has(label) || choices.main === label) return;
    choices.main = label;
    saveChoices(choices);
}

/** 새로 받은 이름과 레벨. 목록을 다시 불러오지 않아도 카드와 사이드바가 화면과 같게 한다. */
export function setBasic({ label }, basic) {
    const { character_name: name, character_level: level } = basic;
    const character = find(label);
    if (character?.isAdded) added.renew(character.ocid, basic);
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

/** 닉네임으로 추가한 캐릭터(isAdded)까지 모두. */
export const all = () => characters;

/** 숨긴 캐릭터를 다시 보인다. 닉네임으로 찾았을 때도 부른다. */
export function unhide(label) {
    choices.hidden.delete(label);
    choices.shown.add(label);
    saveChoices(choices);
    update();
}

/** 키와 함께 지우는 것. 즐겨찾기와 숨긴 캐릭터는 남긴다. */
export function forgetToolChoices() {
    choices.weeklyBoss.clear();
    choices.includesSoul = false;
    saveChoices(choices);
}

/** 키 없이 저장한 것을 지울 때. 즐겨찾기까지 모두 처음으로 돌린다. */
export function forgetChoices() {
    try {
        localStorage.removeItem(STORED);
    } catch {
        // 막힌 저장소에는 둔 적이 없다.
    }
    Object.assign(choices, readChoices());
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
    const next = [card?.nextElementSibling, card?.previousElementSibling].find(item => item?.matches(".card"));
    switch (button.dataset.action) {
        case "pick":
            return character;
        case "favorite":
            if (!choices.favorites.delete(character.label)) choices.favorites.add(character.label);
            // 보던 캐릭터에 별을 켰으면 다음에 그것을 연다.
            if (character.label === active) keepLast(active);
            // 레벨이 낮은 캐릭터가 즐겨찾기에서 빠져도 사라지지 않게 한다.
            choices.shown.add(character.label);
            break;
        case "hide":
            if (character.isAdded) {
                added.remove(character.ocid);
                characters = characters.filter(item => item !== character);
                card.remove();
            } else if (isHidden(character)) {
                unhide(character.label);
                break;
            } else {
                choices.hidden.add(character.label);
                choices.shown.delete(character.label);
            }
            choices.favorites.delete(character.label);
            break;
        case "toggle-hidden":
            showsHidden = !showsHidden;
            break;
    }
    saveChoices(choices);
    const cards = picker.querySelector(".shown"), { top } = cards.getBoundingClientRect();
    update();
    // 휴대폰 폭에서는 숨긴 수가 생기면 제목이 두 줄이 된다.
    window.scrollBy(0, cards.getBoundingClientRect().top - top);
    if (button.dataset.action === "toggle-hidden" && showsHidden) {
        const note = element("hidden-part").firstElementChild;
        note.focus({ preventScroll: true });
        note.scrollIntoView();
        return undefined;
    }
    // 이어서 숨길 수 있게 그 자리에 온 카드로 초점을 옮긴다. 남은 카드가 없으면 펼치는 버튼으로, 그것도 없으면 누른 버튼이나 제목에 둔다.
    const targets = button.dataset.action === "hide" ? [next?.querySelector(".hide"), picker.querySelector(".hidden-toggle"), button, picker.querySelector("h2")] : [button];
    targets.find(target => target?.checkVisibility()).focus({ preventScroll: true });
    return undefined;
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
    // "내 캐릭터 모두 보기" 카드는 떼지 않아 그 앞에 놓는다.
    picker.querySelector(".shown").prepend(...shown.map(character => character.card));
    picker.querySelector(".hidden-cards").append(...hidden.map(character => character.card));
    element("hidden-part").hidden = !showsHidden || hidden.length === 0;
    const toggle = picker.querySelector(".hidden-toggle");
    toggle.hidden = hidden.length === 0;
    toggle.textContent = `숨김 ${hidden.length}명${showsHidden ? " 접기" : ""}`;
    toggle.ariaExpanded = showsHidden;

    for (const character of [...shown, ...hidden]) {
        const { label, name, card } = character;
        const isFavorite = choices.favorites.has(label);
        markCurrent(card, character === current);
        const star = card.querySelector(".star");
        star.textContent = isFavorite ? "★" : "☆";
        star.classList.toggle("on", isFavorite);
        star.title = isFavorite ? "즐겨찾기 해제" : "즐겨찾기에 추가";
        star.ariaLabel = `${name} ${star.title}`;
        const hide = card.querySelector(".hide");
        hide.textContent = character.isAdded ? "빼기" : isHidden(character) ? "다시 보이기" : "숨기기";
        hide.ariaLabel = `${name} ${character.isAdded ? "목록에서 " : ""}${hide.textContent}`;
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
    switcher.querySelector(".star").hidden = !choices.favorites.has(character.label);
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

// 다른 탭에서 바꾼 즐겨찾기와 숨김을 따라간다. 그러지 않으면 여기서 저장할 때 지워진다. 보고 있는 월드는 탭마다 다르다.
window.addEventListener("storage", ({ key }) => {
    // 넥슨을 부를 때마다 횟수도 저장된다. 그때마다 카드를 다시 놓으면 누르던 클릭이 사라진다. 저장소를 통째로 비우면 이름이 없다.
    if (key !== STORED && key !== null) return;
    Object.assign(choices, readChoices(), { world: choices.world });
    update();
});
