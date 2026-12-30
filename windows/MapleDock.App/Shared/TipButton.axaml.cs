using Avalonia.Controls;

namespace MapleDock.App.Shared;

/// <summary>마우스를 올리거나 누르면 설명이 뜨는 자리. 키보드로도 연다.</summary>
public sealed partial class TipButton : Button
{
    public TipButton() => InitializeComponent();
}
