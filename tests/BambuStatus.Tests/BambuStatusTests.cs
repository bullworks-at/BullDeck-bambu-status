using System.Xml.Linq;
using BambuStatus;
using Xunit;

public class StateTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.Now;

    [Fact]
    public void Merges_partial_reports()
    {
        var st = new PrinterState();
        Assert.True(st.Merge("""{"print":{"gcode_state":"RUNNING","mc_percent":42,"mc_remaining_time":75,"nozzle_temper":219.6,"bed_temper":64.9,"subtask_name":"Halter"}}""", Now));
        Assert.True(st.Merge("""{"print":{"mc_percent":43}}""", Now));
        Assert.Equal("RUNNING", st.GcodeState);
        Assert.Equal(43, st.Percent);
        Assert.Equal(75, st.RemainingMin);
        Assert.Equal("Halter", st.JobName);
        Assert.Equal(219.6, st.Nozzle!.Value, 1);
    }

    [Theory]
    [InlineData("""{"info":{}}""")]
    [InlineData("kein json")]
    public void Ignores_other_messages(string json) => Assert.False(new PrinterState().Merge(json, Now));

    [Theory]
    [InlineData(75, "1:15 h")]
    [InlineData(45, "45 min")]
    public void Remaining_time(int min, string text) => Assert.Equal(text, View.Remaining(min));

    [Fact]
    public void Colors_by_state()
    {
        var st = new PrinterState();
        st.Merge("""{"print":{"gcode_state":"PAUSE"}}""", Now);
        Assert.Equal(View.Orange, View.StateColor(st));
        st.Merge("""{"print":{"gcode_state":"RUNNING","print_error":50348044}}""", Now);
        Assert.Equal(View.Red, View.StateColor(st));
    }

    [Fact]
    public void Key_images_are_valid_svg()
    {
        XElement.Parse(KeyImages.Svg(new KeyView("Druck", "42 %", "noch 1:15 h", 0.42)));
        XElement.Parse(KeyImages.Svg(new KeyView("Drucker", "", "Keine Verbindung: <Zeitüberschreitung> & mehr", Dim: true)));
        XElement.Parse(KeyImages.CameraSvg(true, ""));
    }
}

public class ProtocolTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(16383)]
    [InlineData(2_097_151)]
    public void Mqtt_length_roundtrip(int len)
    {
        var ms = new MemoryStream();
        MqttClient.WriteLength(ms, len);
        ms.Position = 0;
        Assert.Equal(len, MqttClient.ReadLength(ms));
    }

    [Fact]
    public void Camera_auth_packet()
    {
        var p = Camera.AuthPacket("bblp", "12345678");
        Assert.Equal(80, p.Length);
        Assert.Equal(0x40, p[0]);
        Assert.Equal((byte)'b', p[16]);
        Assert.Equal((byte)'1', p[48]);
    }
}
