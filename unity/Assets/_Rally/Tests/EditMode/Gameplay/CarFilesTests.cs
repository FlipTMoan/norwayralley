using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Gameplay;
using Rally.Vehicle;

namespace Rally.Tests
{
    public class CarFilesTests
    {
        [Test]
        public void TheListNamesTheCarsInChooserOrder()
        {
            var d = CarFiles.Parse("volvo240 volvo240-1a.bundle\nporsche porsche-2b.bundle\nshared shared-3c.bundle\n\n");
            Assert.AreEqual("volvo240-1a.bundle", d["volvo240"]);
            Assert.AreEqual(3, d.Count);
            CollectionAssert.AreEqual(new[] { CarKind.Porsche, CarKind.Volvo240 }, new CarFiles(d, null).Kinds);
        }

        [Test]
        public void OneFetchPerCarAndAFailedOneIsAskedAgain()
        {
            var asked = new List<string>();
            var never = new TaskCompletionSource<byte[]>();
            bool down = false;
            var files = new CarFiles(CarFiles.Parse("porsche p\nvolvo240 v\nshared s"), f => { asked.Add(f); return down ? Task.FromException<byte[]>(new Exception("down")) : never.Task; });
            var first = files.Get(CarKind.Porsche);
            Assert.AreSame(first, files.Get(CarKind.Porsche));
            CollectionAssert.AreEqual(new[] { "s", "p" }, asked);
            Assert.IsNull(files.Ready(CarKind.Porsche));

            down = true; asked.Clear();
            files = new CarFiles(CarFiles.Parse("porsche p\nshared s"), f => { asked.Add(f); return down ? Task.FromException<byte[]>(new Exception("down")) : never.Task; });
            Assert.IsTrue(files.Get(CarKind.Porsche).IsFaulted, "three tries, then it is over");
            down = false; asked.Clear();
            Assert.IsFalse(files.Get(CarKind.Porsche).IsFaulted);
            CollectionAssert.AreEqual(new[] { "s", "p" }, asked, "and asked again by the next call");
        }
    }
}
