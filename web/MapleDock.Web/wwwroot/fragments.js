import { Failure, fetchText, unreadable } from "./nexon.js";

// Cloud Run 이 요청을 끊는 30초(run.tf)보다 조금 짧다. 두지 않으면 끝내 오지 않는 답 하나가 그 캐릭터의 모든 탭을 막는다.
const TIMEOUT = 28_000;

/** 넥슨의 응답은 되풀이가 많아 압축하면 크게 준다. 압축할 줄 모르는 브라우저는 그대로 보낸다. */
async function pack(json) {
    const headers = { "Content-Type": "application/json" };
    if (!globalThis.CompressionStream) return { headers, body: json };
    const compressed = new Blob([json]).stream().pipeThrough(new CompressionStream("gzip"));
    return { headers: { ...headers, "Content-Encoding": "gzip" }, body: await new Response(compressed).arrayBuffer() };
}

/** 넥슨 응답을 우리 서버에 보내 화면 조각을 받는다. 조각은 화면에 붙일 때까지 그림을 부르지 않는다. */
export async function render(fragment, json, signal) {
    let response, html;
    try {
        ({ response, body: html } = await fetchText(`/fragments/${fragment}`, { method: "POST", ...await pack(json) }, TIMEOUT, signal));
    } catch {
        throw new Failure("서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.", { isOffline: true });
    }
    // 받은 자료 탓인 것은 이 둘뿐이다. 실행 환경도 429 를 준다.
    if ([400, 413].includes(response.status)) throw unreadable();
    // 창을 열어 둔 사이에 배포해 없어진 조각이다.
    if ([404, 405].includes(response.status)) throw new Failure("새 버전이 나왔습니다. 페이지를 새로고침해 주세요.");
    if (!response.ok) throw new Failure("화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요.");
    const template = document.createElement("template");
    template.innerHTML = html;
    return template.content;
}
