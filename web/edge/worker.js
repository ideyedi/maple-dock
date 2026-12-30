// 파일이 아닌 요청(첫 화면, 화면 조각, 넥슨을 대신 부르는 길)을 Cloud Run 으로 넘긴다. 주소(ORIGIN)는 리포에 두지 않고 wrangler 를 돌릴 때 --var 로 준다.
/** 횟수를 세는 단위. IPv6 는 한 집에 /64 하나를 통째로 주어, 앞의 네 묶음만 본다. 웹의 LookupLimits.VisitorOf 와 같다. */
function burstKeyOf(address) {
    if (address.includes(".")) return address;
    const [front, back] = address.split("::").map(part => part.split(":").filter(Boolean));
    const zeros = back ? Array(8 - front.length - back.length).fill("0") : [];
    return [...front, ...zeros, ...back ?? []].slice(0, 4).join(":");
}

export default {
    async fetch(request, { ORIGIN, FRONT_SECRET, VISITOR_BURST }) {
        // Cloudflare 가 적는 값이라 방문자가 꾸미지 못한다.
        const visitor = request.headers.get("CF-Connecting-IP");
        const { success } = await VISITOR_BURST.limit({ key: burstKeyOf(visitor) });
        if (!success) return new Response("요청이 몰려 받지 못했습니다. 1분 뒤에 다시 시도해 주세요.", { status: 429 });
        const { pathname, search } = new URL(request.url);
        // 주소를 이어 붙인다. "//다른.곳" 같은 경로를 new URL 로 풀면 다른 서버를 부른다.
        const passed = new Request(ORIGIN + pathname + search, request);
        // 웹은 비밀값이 맞는 요청만 받고 이 주소로 방문자를 가른다(FrontGate.cs). 방문자가 같은 이름으로 보낸 것은 덮어쓴다.
        passed.headers.set("X-Front-Secret", FRONT_SECRET);
        passed.headers.set("X-Front-Visitor", visitor);
        return fetch(passed, { redirect: "manual" });
    },
};
