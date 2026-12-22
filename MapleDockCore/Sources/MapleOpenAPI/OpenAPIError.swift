import Foundation

/// 받는 쪽이 다르게 처리해야 하는 단위로만 나눈다. 주소에 ocid 가 들어 있어 원래 오류는 싣지 않는다.
public enum OpenAPIError: Error, Equatable {
    case invalidKey
    case invalidIdentifier
    case invalidParameter
    /// 서버가 호출량 초과로 거절했다. 초당 한도인지 일일 한도인지는 구분되지 않는다.
    case callLimitExceeded
    /// 앱에 입력한 일일 한도를 다 써서 요청을 보내지 않았다.
    case dailyLimitReached
    /// 키를 지우거나 바꿔서 이 키로는 더 부르지 않는다.
    case keyRevoked
    /// 200 으로 왔지만 약속한 형식이 아니거나 지나치게 크다.
    case malformedResponse
    case dataNotReady
    case underMaintenance
    case network(URLError.Code)
    case unexpected(status: Int, code: String?)

    init(status: Int, body: Data) {
        struct Body: Decodable {
            struct Detail: Decodable { let name: String }
            let error: Detail
        }
        let code = try? JSONDecoder().decode(Body.self, from: body).error.name
        self = switch code {
        case "OPENAPI00003": .invalidIdentifier
        case "OPENAPI00004": .invalidParameter
        case "OPENAPI00005": .invalidKey
        case "OPENAPI00007": .callLimitExceeded
        case "OPENAPI00009": .dataNotReady
        case "OPENAPI00010", "OPENAPI00011": .underMaintenance
        default: status == 429 ? .callLimitExceeded : .unexpected(status: status, code: code)
        }
    }
}
