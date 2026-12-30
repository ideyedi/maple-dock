// 파일이 아닌 요청(첫 화면, 화면 조각)을 Cloud Run 으로 넘긴다. 주소(ORIGIN)는 리포에 두지 않고 wrangler 를 돌릴 때 --var 로 준다.
export default {
    fetch(request, { ORIGIN }) {
        const { pathname, search } = new URL(request.url);
        // 주소를 이어 붙인다. "//다른.곳" 같은 경로를 new URL 로 풀면 다른 서버를 부른다.
        return fetch(new Request(ORIGIN + pathname + search, request), { redirect: "manual" });
    },
};
