using Newtonsoft.Json.Linq;
using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class SettingFlagTests {
		[Fact]
		public void ABooleanReadsAsItself() {
			Assert.Equal((true, (string) null), SettingFlag.Read(true, false));
			Assert.Equal((false, (string) null), SettingFlag.Read(false, true));
		}

		[Theory]
		[InlineData("true", true)]
		[InlineData("false", false)]
		[InlineData(" TRUE ", true)]
		[InlineData("False", false)]
		[InlineData("1", true)]
		[InlineData("0", false)]
		public void AStringHoldingABooleanIsAccepted(string raw, bool expected) {
			var result = SettingFlag.Read(raw, !expected);
			Assert.Equal(expected, result.Value);
			Assert.Null(result.Problem);
		}

		[Theory]
		[InlineData("yes")]
		[InlineData("on")]
		[InlineData("")]
		[InlineData("2")]
		public void AnUnclearValueFallsBackAndSaysWhy(string raw) {
			var result = SettingFlag.Read(raw, true);
			Assert.True(result.Value);
			Assert.NotNull(result.Problem);
		}

		[Fact]
		public void AMissingOrNullValueFallsBackSilently() {
			Assert.Equal((true, (string) null), SettingFlag.Read(null, true));
			Assert.Equal((false, (string) null), SettingFlag.Read(null, false));
		}

		[Fact]
		public void AJsonNullFallsBackSilently() {
			Assert.Equal((false, (string) null), SettingFlag.Read(JValue.CreateNull(), false));
		}

		[Fact]
		public void JsonTypedValuesAreRead() {
			Assert.Equal((true, (string) null), SettingFlag.Read(new JValue(true), false));
			Assert.Equal((false, (string) null), SettingFlag.Read(new JValue("false"), true));
			Assert.Equal((true, (string) null), SettingFlag.Read(new JValue(1), false));
			Assert.NotNull(SettingFlag.Read(new JValue("yes"), false).Problem);
		}
	}
}
