namespace MapleDock.App.Auction;

/// <param name="DataFolder">로그인 상태가 남는 폴더. 정하지 않으면 실행 파일 옆에 생긴다.</param>
internal sealed record AuctionModel(string DataFolder)
{
    public Uri Address { get; init; } = new("https://auction.maplestory.nexon.com/");
}
