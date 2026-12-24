using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.StaticAssets;

namespace MapleDock.Web;

internal static class FingerprintedAssets
{
    /// <summary>
    /// 컴포넌트의 `@Assets["이름"]` 이 지문이 붙어 오래 두고 쓰는 주소를 돌려주게 한다.
    /// MapRazorComponents 를 쓰면 저절로 되지만, 쓰지 않는 Blazor 의 위조 방지 토큰까지 켜야 한다.
    /// </summary>
    public static ResourceAssetCollection Of(IEndpointRouteBuilder app) => new(
    [
        .. from endpoint in app.DataSources.SelectMany(source => source.Endpoints)
           let asset = endpoint.Metadata.GetMetadata<StaticAssetDescriptor>()
           // 압축본도 주소가 같고 선택 조건만 다르다.
           where asset is not null && asset.Selectors.Count == 0
           from property in asset.Properties
           where property.Name == "label"
           select new ResourceAsset(asset.Route, [new ResourceAssetProperty(property.Name, property.Value)]),
    ]);
}
