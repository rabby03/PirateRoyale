using System.Collections;
using System.Linq;
using NUnit.Framework;
using PirateRoyale.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PirateRoyale.PlayTests
{
    public class HubCollectionTests
    {
        [UnityTest]
        public IEnumerator Collection_ContainsKeptCards()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var hub = Object.FindObjectOfType<HubUI>();
            Assert.That(hub != null, Is.True, "hub UI present");

            hub.ShowTab("Deck");
            hub.Refresh();
            yield return null; yield return null;

            var texts = Object.FindObjectsOfType<TextMeshProUGUI>()
                .Select(t => t.text)
                .Where(t => !string.IsNullOrEmpty(t))
                .ToList();
            Assert.That(texts.Any(t => t.Contains("PLAYABLE FLEET (12)")), Is.True,
                "collection header shows the current playable count");
            Assert.That(texts.Any(t => t.Contains("Broadside")), Is.True,
                "Broadside Battery card tile renders in the collection");
            Assert.That(texts.Any(t => t.Contains("Duck Musketeer")), Is.True,
                "Duck Musketeer card tile renders in the collection");
            Assert.That(texts.Any(t => t.Contains("Dolphin Rider")), Is.True,
                "Dolphin Rider card tile renders in the collection");
            Assert.That(texts.Any(t => t.Contains("Dragon Turtle")), Is.True,
                "Dragon Turtle card tile renders in the collection");
        }
    }
}
