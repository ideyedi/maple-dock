import Foundation
import MapleOpenAPI

/// 화면에 보일 문구. 원래 오류 내용은 주소나 경로가 섞일 수 있어 보이지 않는다.
func message(for error: any Error) -> String {
    switch error {
    case OpenAPIError.invalidKey: "API 키가 올바르지 않습니다. 설정에서 키를 확인해 주세요."
    case OpenAPIError.invalidIdentifier, OpenAPIError.invalidParameter: "캐릭터를 찾지 못했습니다."
    case OpenAPIError.callLimitExceeded: "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요."
    case OpenAPIError.dailyLimitReached: "설정한 하루 호출 한도를 다 썼습니다."
    case OpenAPIError.keyRevoked: "API 키가 바뀌어 멈췄습니다."
    case OpenAPIError.dataNotReady: "데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요."
    case OpenAPIError.underMaintenance: "넥슨 점검 중입니다."
    case OpenAPIError.network: "네트워크에 연결하지 못했습니다."
    case OpenAPIError.unexpected(let status, let code): "넥슨 서버 오류입니다(\(code ?? "HTTP \(status)"))."
    case is DecodingError, OpenAPIError.malformedResponse: "응답을 해석하지 못했습니다."
    default: "처리하지 못했습니다."
    }
}
