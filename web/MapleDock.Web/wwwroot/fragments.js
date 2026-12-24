import { Failure, unreadable } from "./nexon.js";

export const unreachable = () => new Failure("서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.", { isOffline: true });

/** 넥슨 응답을 우리 서버에 보내 화면 조각을 받는다. 조각은 화면에 붙일 때까지 그림을 부르지 않는다. */
export async function render(fragment, json, signal) {
    let response, html;
    try {
        response = await fetch(`/fragments/${fragment}`, { method: "POST", headers: { "Content-Type": "application/json" }, body: json, signal });
        html = await response.text();
    } catch {
        throw unreachable();
    }
    // 받은 자료 탓인 것은 이 둘뿐이다. 실행 환경도 429 를 준다.
    if ([400, 413].includes(response.status)) throw unreadable();
    if (!response.ok) throw new Failure("화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요.");
    const template = document.createElement("template");
    template.innerHTML = html;
    return template.content;
}
