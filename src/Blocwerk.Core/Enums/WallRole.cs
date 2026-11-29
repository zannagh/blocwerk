namespace Blocwerk.Core.Enums;

public enum WallRole
{
    Member = 0,
    Admin = 1,

    /// <summary>
    /// Can use the wall hold editor (single- and multi-image walls) but cannot change wall
    /// settings, photos, shape, API keys, maintenance, or membership. Sits between
    /// <see cref="Member"/> and <see cref="Admin"/> in capability: owner ⊇ admin ⊇ moderator ⊇ member.
    /// </summary>
    Moderator = 2,

    /// <summary>
    /// A read-only member: sees what a member sees and can change nothing on the wall, their own ticks included. Below
    /// <see cref="Member"/> in capability. Set and lifted by a wall admin; the refusal is
    /// <see cref="Access.GuestWriteInterceptor"/>.
    /// </summary>
    Guest = 3,
}
