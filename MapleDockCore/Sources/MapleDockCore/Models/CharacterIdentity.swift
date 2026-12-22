public struct CharacterID: Sendable, Decodable {
    public let ocid: String
}

public struct CharacterList: Sendable, Decodable {
    public let accounts: [Account]

    public struct Account: Sendable, Decodable {
        public let id: String
        public let characters: [Character]

        enum CodingKeys: String, CodingKey {
            case id = "account_id"
            case characters = "character_list"
        }
    }

    public struct Character: Sendable, Decodable {
        public let ocid: String
        public let name: String
        public let world: String
        public let job: String
        public let level: Int

        enum CodingKeys: String, CodingKey {
            case ocid
            case name = "character_name"
            case world = "world_name"
            case job = "character_class"
            case level = "character_level"
        }
    }

    enum CodingKeys: String, CodingKey {
        case accounts = "account_list"
    }
}
