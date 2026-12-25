using Newtonsoft.Json.Linq;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// ogamed answers the lithium start and stop routes with the OrionActionResult object (Success, Status, Message), not a bool.
	public class OrionLithiumResultTests {
		[Fact]
		public void TheLithiumReplyDeserializesIntoTheActionResult() {
			var reply = JObject.Parse("{\"Success\":true,\"Status\":\"ok\",\"Message\":\"started\"}");
			var result = reply.ToObject<OrionActionResult>();
			Assert.True(result.Success);
			Assert.Equal("started", result.Message);
		}

		[Fact]
		public void AFailedLithiumReplyKeepsItsMessage() {
			var reply = JObject.Parse("{\"Success\":false,\"Status\":\"error\",\"Message\":\"no lithium\"}");
			var result = reply.ToObject<OrionActionResult>();
			Assert.False(result.Success);
			Assert.Equal("no lithium", result.Message);
		}
	}
}
