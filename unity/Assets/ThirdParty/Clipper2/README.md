# Clipper2 (vendored)

Angus Johnson's Clipper2, the official C# source (`CSharp/Clipper2Lib`), unchanged.

- Source: https://github.com/AngusJohnson/Clipper2
- Release tag `Clipper2_2.0.1`, commit `21ebba05db8894f0c7217ad35ea518080f324946` (2025-12-20)
- Licence: Boost Software License 1.0 (`LICENSE.txt`)

Used by `Rally.Roads` (`RibbonMesh.Union.cs`) for the union, closing and inset of junction outlines. Pure managed C#
(no unsafe code, no threads), so it builds for WebGL / IL2CPP. To update: replace the `.cs` files from a newer tag and
note the tag and commit here.
