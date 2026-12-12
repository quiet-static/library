using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using QuietStatic.Toolkit.Editor.Tooling;
using UnityEditor;

namespace QuietStatic.Tests.EditMode
{
    public sealed class EditorMenuRegistrationTests
    {
        [Test]
        public void QuietStaticCommands_AreGroupedWithoutDuplicateOrLegacyRegistrations()
        {
            var registrations = typeof(ContentWorkspaceWindow).Assembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .SelectMany(method => method.GetCustomAttributesData())
                .Where(attribute => attribute.AttributeType == typeof(MenuItem))
                .Select(attribute => (Path: (string)attribute.ConstructorArguments[0].Value,
                    Validate: attribute.ConstructorArguments.Count > 1 &&
                        (bool)attribute.ConstructorArguments[1].Value))
                .ToArray();

            Assert.That(registrations.Select(entry => entry.Path),
                Has.None.StartsWith("Tools/Quiet Static/"));
            string[] expectedCommands =
            {
                "Quiet Static/Authoring/Workspace",
                "Quiet Static/Authoring/Cinematic Trees",
                "Quiet Static/Authoring/Props/Prop Management",
                "Quiet Static/Authoring/Props/Prop Placement Mode",
                "Quiet Static/Authoring/Props/Prop Selection Mode",
                "Quiet Static/Setup/Project Setup",
                "Quiet Static/Setup/Import and Open Executable Example",
                "Quiet Static/Validation/Validate Project",
                "Quiet Static/Debugging/Create Debug Dashboard",
                "Quiet Static/Utilities/Import Dialogue JSON...",
                "Quiet Static/Utilities/Shader & Materials",
                "Quiet Static/Utilities/Materials/Bulk Material Creator",
                "Quiet Static/Utilities/Materials/Batch Extract Materials",
            };

            var commands = registrations.Where(entry => entry.Path.StartsWith("Quiet Static/", StringComparison.Ordinal));
            Assert.That(commands.Where(entry => !entry.Validate).Select(entry => entry.Path),
                Is.EquivalentTo(expectedCommands));
            Assert.That(commands.Where(entry => entry.Validate).Select(entry => entry.Path),
                Is.EquivalentTo(new[]
                {
                    "Quiet Static/Authoring/Props/Prop Placement Mode",
                    "Quiet Static/Authoring/Props/Prop Selection Mode",
                }));
        }
    }
}
