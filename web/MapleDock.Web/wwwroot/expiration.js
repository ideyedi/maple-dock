// 만료 탭의 종류 고르기와 탭의 배지. 목록을 모두 받아 두어 서버를 다시 부르지 않는다.
import { fitTabs } from "./tabs.js";

/** 고른 종류의 줄만 보인다. 고른 것은 picks.kind 에 적어, 새로 그려도 남는다. */
export function watchKinds(content, picks) {
    const kinds = [...content.querySelectorAll("[data-filter]")];
    const rows = [...content.querySelectorAll("[data-category]")];
    content.addEventListener("click", event => {
        const chosen = event.target.closest("[data-filter]");
        if (!chosen) return;
        picks.kind = chosen.dataset.filter;
        show(picks.kind);
    });
    // 항목이 없으면 버튼도 목록도 없다.
    if (picks.kind && kinds.length > 0) show(picks.kind);

    function show(filter) {
        for (const kind of kinds) kind.ariaPressed = kind.dataset.filter === filter;
        for (const row of rows) row.hidden = filter !== "" && row.dataset.category !== filter;
        const isEmpty = rows.every(row => row.hidden);
        content.querySelector(".scroll").hidden = isEmpty;
        content.querySelector(".no-match").hidden = !isEmpty;
    }
}

/** 장비 탭과 그 아래 만료의 배지. count 는 만료됐거나 7일 안에 끝나는 수이고, 0 이면 배지를 숨긴다. */
export function showUrgent(count) {
    for (const badge of document.querySelectorAll("#character [role=tab] .badge")) {
        badge.hidden = count === 0;
        badge.textContent = count;
        badge.parentElement.ariaLabel = count === 0 ? null : `${badge.previousElementSibling.textContent}, 곧 만료 ${count}건`;
    }
    fitTabs();
}
