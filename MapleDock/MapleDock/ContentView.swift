import SwiftUI

struct ContentView: View {
    var body: some View {
        TabView {
            Tab("웹 옥션", systemImage: "storefront") {
                AuctionWebView()
            }
        }
        .frame(minWidth: 1000, minHeight: 700)
    }
}

#Preview {
    ContentView()
}
