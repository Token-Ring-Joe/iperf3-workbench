using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Tests;

public class ErrorEventTests
{
    [Theory]
    [InlineData("iperf3: error - the server is busy running a test. try again later", ErrorKind.ServerBusy)]
    [InlineData("iperf3: error - unable to connect to server - server may have stopped running or use a different port, firewall issue, etc.: Connection refused", ErrorKind.Unreachable)]
    [InlineData("iperf3: error - unable to resolve host: Name or service not known", ErrorKind.UnknownHost)]
    [InlineData("unable to connect to server - server may have stopped running or use a different port, firewall issue, etc.: Name or service not known", ErrorKind.UnknownHost)]
    [InlineData("unable to connect to server - server may have stopped running or use a different port, firewall issue, etc.: Operation now in progress", ErrorKind.Timeout)]
    [InlineData("unable to connect to server: Connection timed out", ErrorKind.Timeout)]
    [InlineData("unable to connect to server: No route to host", ErrorKind.Unreachable)]
    [InlineData("iperf3: error - control socket has closed unexpectedly", ErrorKind.Disconnected)]
    [InlineData("iperf3: error - something new", ErrorKind.Other)]
    public void Fehlertexte_werden_zugeordnet(string text, ErrorKind kind) =>
        Assert.Equal(kind, ErrorEvent.FromText(text).Kind);
}
