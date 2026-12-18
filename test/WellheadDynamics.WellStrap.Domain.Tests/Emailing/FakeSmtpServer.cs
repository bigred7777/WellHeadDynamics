using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// A mail server small enough to live inside a test: it listens on this machine, speaks enough of
/// the protocol to be sent one message without encryption, and keeps what it was sent.
/// </summary>
public sealed class FakeSmtpServer : IDisposable
{
    public sealed record Received(string From, string To, string Data, bool SignedIn);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();

    public FakeSmtpServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public List<Received> Messages { get; } = new();

    /// <summary>The sign-in it accepts. Anything else is refused.</summary>
    public (string UserName, string Password)? Accepts { get; set; }

    /// <summary>A from address it will not send for.</summary>
    public string? RefusesFrom { get; set; }

    /// <summary>Takes the connection and never says anything.</summary>
    public bool Hangs { get; set; }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => TalkAsync(client));
            }
        }
        catch (Exception refused) when (refused is OperationCanceledException or ObjectDisposedException or SocketException)
        {
        }
    }

    private async Task TalkAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                if (Hangs)
                {
                    await Task.Delay(Timeout.Infinite, _stop.Token);
                }

                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 fake.example ESMTP");

                string from = "", to = "";
                var signedIn = false;
                while (await reader.ReadLineAsync() is { } line)
                {
                    var command = line.ToUpperInvariant();
                    if (command.StartsWith("EHLO") || command.StartsWith("HELO"))
                    {
                        await writer.WriteLineAsync("250-fake.example");
                        await writer.WriteLineAsync("250-AUTH PLAIN LOGIN");
                        await writer.WriteLineAsync("250 8BITMIME");
                    }
                    else if (command.StartsWith("AUTH PLAIN"))
                    {
                        var given = line.Length > 11 ? line[11..] : "";
                        if (given.Length == 0)
                        {
                            await writer.WriteLineAsync("334 ");
                            given = await reader.ReadLineAsync() ?? "";
                        }

                        var parts = Encoding.UTF8.GetString(Convert.FromBase64String(given)).Split('\0');
                        signedIn = await AnswerSignInAsync(writer, parts[^2], parts[^1]);
                    }
                    else if (command.StartsWith("AUTH LOGIN"))
                    {
                        await writer.WriteLineAsync("334 VXNlcm5hbWU6");
                        var user = Encoding.UTF8.GetString(Convert.FromBase64String(await reader.ReadLineAsync() ?? ""));
                        await writer.WriteLineAsync("334 UGFzc3dvcmQ6");
                        var password = Encoding.UTF8.GetString(Convert.FromBase64String(await reader.ReadLineAsync() ?? ""));
                        signedIn = await AnswerSignInAsync(writer, user, password);
                    }
                    else if (command.StartsWith("MAIL FROM:"))
                    {
                        from = Between(line);
                        if (string.Equals(from, RefusesFrom, StringComparison.OrdinalIgnoreCase))
                        {
                            await writer.WriteLineAsync("550 5.7.1 Sender not allowed");
                        }
                        else
                        {
                            await writer.WriteLineAsync("250 OK");
                        }
                    }
                    else if (command.StartsWith("RCPT TO:"))
                    {
                        to = Between(line);
                        await writer.WriteLineAsync("250 OK");
                    }
                    else if (command == "DATA")
                    {
                        await writer.WriteLineAsync("354 Go ahead");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync() is { } dataLine && dataLine != ".")
                        {
                            data.AppendLine(dataLine.StartsWith("..") ? dataLine[1..] : dataLine);
                        }

                        lock (Messages)
                        {
                            Messages.Add(new Received(from, to, data.ToString(), signedIn));
                        }

                        await writer.WriteLineAsync("250 OK queued");
                    }
                    else if (command == "QUIT")
                    {
                        await writer.WriteLineAsync("221 Bye");
                        return;
                    }
                    else if (command == "RSET" || command == "NOOP")
                    {
                        await writer.WriteLineAsync("250 OK");
                    }
                    else
                    {
                        await writer.WriteLineAsync("502 Command not implemented");
                    }
                }
            }
            catch (Exception refused) when (refused is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
            {
            }
        }
    }

    private async Task<bool> AnswerSignInAsync(StreamWriter writer, string user, string password)
    {
        if (Accepts is { } accepted && accepted.UserName == user && accepted.Password == password)
        {
            await writer.WriteLineAsync("235 2.7.0 Authentication successful");
            return true;
        }

        await writer.WriteLineAsync("535 5.7.8 Authentication failed");
        return false;
    }

    private static string Between(string line)
    {
        var open = line.IndexOf('<');
        var close = line.IndexOf('>');
        return open >= 0 && close > open ? line[(open + 1)..close] : "";
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
