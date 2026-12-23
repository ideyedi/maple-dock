import MapleOpenAPI

/// 로그인 키체인에 키를 둔다.
nonisolated struct SecurityToolKeyStore: APIKeyStore {
    private static let item = KeychainItem(service: "com.ideyedi.MapleDock.openapi", account: "nexon-open-api")

    func save(_ key: APIKey) async throws { try await Self.item.save(key.value) }

    func load() async throws -> APIKey? { try await Self.item.load().flatMap(APIKey.init) }

    func delete() async throws { try await Self.item.delete() }
}
