using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace MapleDock.App.Shared;

/// <summary>보이는 글과 읽는 글이 다른 글자. TextBlock 은 AutomationProperties.Name 을 적어도 보이는 글을 읽는다.</summary>
public sealed class NamedText : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(NamedText owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() => AutomationProperties.GetName(Owner) ?? base.GetNameCore();
    }
}
