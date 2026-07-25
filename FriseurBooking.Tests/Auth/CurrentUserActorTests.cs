using FluentAssertions;
using FriseurBooking.Application.Common.Interfaces;

namespace FriseurBooking.Tests.Auth;

/// <summary>
/// (Ticket 11B) ICurrentUser.ActorName — nguồn "actor" cho ActivityLog. Đã login + có tên -> tên thật;
/// chưa login / login chung không tên -> fallback "Empfang" (đúng hành vi v1).
/// </summary>
public class CurrentUserActorTests
{
    private sealed class FakeCurrentUser(bool authenticated, string? name) : ICurrentUser
    {
        public bool IsAuthenticated => authenticated;
        public string? DisplayName => name;
    }

    // ActorName là default interface member -> phải gọi QUA kiểu ICurrentUser (không lộ trên kiểu cụ thể).
    [Fact]
    public void ActorName_DaLogin_CoTen_TraTenThat()
        => ((ICurrentUser)new FakeCurrentUser(true, "Anh Hưng")).ActorName.Should().Be("Anh Hưng");

    [Fact]
    public void ActorName_ChuaLogin_FallbackEmpfang()
        => ((ICurrentUser)new FakeCurrentUser(false, "Anh Hưng")).ActorName.Should().Be("Empfang");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ActorName_LoginChungKhongTen_FallbackEmpfang(string? name)
        => ((ICurrentUser)new FakeCurrentUser(true, name)).ActorName.Should().Be("Empfang");
}
