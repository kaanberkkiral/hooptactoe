namespace HoopTacToe.Application.Abstractions.Identity;

/// <summary>Open real-time connections of the users (implemented by the Web layer).</summary>
public interface IUserConnections
{
    /// <summary>Closes every open connection of the user.</summary>
    void Disconnect(int userId);
}
