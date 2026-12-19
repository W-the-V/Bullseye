using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.Web.Data;

/// <summary>Sample catalog. All brands are fictional.</summary>
public static class SeedCatalog
{
    public static IReadOnlyList<Category> Create()
    {
        var categories = new List<Category>();

        Category Add(string name, string image, string description)
        {
            var category = new Category
            {
                Name = name,
                Slug = SlugGenerator.Create(name),
                Description = description,
                ImageUrl = Image(image),
                SortOrder = categories.Count,
            };
            categories.Add(category);
            return category;
        }

        var recurve = Add("Recurve Bows", "recurve-blue", "Takedown and Olympic-style bows, from first lessons to ranking rounds.");
        var compound = Add("Compound Bows", "compound-black", "Cams and let-off for hunting, 3D courses and target lanes.");
        var traditional = Add("Traditional Bows", "longbow-yew", "Longbows and horsebows. No sights, just instinct.");
        var arrows = Add("Arrows", "arrows-carbon", "Carbon, aluminum and wood, fletched and ready to shoot.");
        var targets = Add("Targets", "target-face", "Paper faces, foam blocks and stands for range or backyard.");
        var accessories = Add("Accessories", "quiver", "Sights, stabilizers, quivers and protection.");

        Product(recurve, "Fledgling 62 Takedown Recurve", "Greywater", 119.00m, 24, "recurve-red", SkillLevel.Beginner, true,
            "A light 62-inch takedown bow that makes first lessons easy.",
            "Our most recommended first bow. The limbs bolt on by hand, so you can move up in draw weight as you get stronger without replacing the riser. Bushings are fitted for a sight and stabilizer when you’re ready for them.",
            "Bow length: 62 in\nDraw weight: 20 lb at 28 in\nHand: Right\nRiser: Laminated hardwood\nBrace height: 7.5–8.25 in");
        Product(recurve, "Meridian 68 Olympic Recurve", "Aurelian", 549.00m, 8, "recurve-blue", SkillLevel.Advanced, true,
            "Machined riser and carbon limbs for competition, with sight and long rod.",
            "A full competition setup. The machined aluminum riser has adjustable limb pockets for tiller and alignment, and the carbon-foam limbs stay smooth well past 28 inches. Supplied with a target sight and long rod.",
            "Bow length: 68 in\nDraw weight: 34 lb at 28 in\nHand: Right\nRiser: Machined aluminum, 25 in\nLimbs: Carbon and foam core", 619.00m);
        Product(recurve, "Solstice 66 Club Recurve", "Aurelian", 289.00m, 15, "recurve-gold", SkillLevel.Intermediate, false,
            "The step between a first bow and a competition rig.",
            "A cast aluminum riser with standard limb fittings, so it grows with you. Stable in the hand, forgiving of a rushed release, and ready for a clicker and plunger.",
            "Bow length: 66 in\nDraw weight: 28 lb at 28 in\nHand: Right\nRiser: Cast aluminum, 25 in\nLimbs: Fiberglass and maple");
        Product(recurve, "Timberline Field Recurve", "Greywater", 219.00m, 11, "recurve-wood", SkillLevel.Intermediate, false,
            "A quiet 60-inch hardwood recurve for field and 3D courses.",
            "Short enough to carry through trees and smooth enough to shoot all afternoon. The shelf is radiused so you can shoot off it directly or fit a rest.",
            "Bow length: 60 in\nDraw weight: 40 lb at 28 in\nHand: Right\nRiser: Walnut and maple\nBrace height: 7.25–8 in");

        Product(compound, "Vantage 32 Compound", "Ironwood", 749.00m, 6, "compound-black", SkillLevel.Advanced, true,
            "A 32-inch hunting compound that holds steady at full draw.",
            "A long riser and parallel limbs take the kick out of the shot. The draw length adjusts in half-inch steps with no bow press, and the back wall is firm.",
            "Axle to axle: 32 in\nDraw weight: 60–70 lb\nDraw length: 26–31 in\nLet-off: 80%\nHand: Right\nMass weight: 4.2 lb");
        Product(compound, "Pathfinder Adjustable Compound", "Ironwood", 379.00m, 14, "compound-green", SkillLevel.Beginner, true,
            "One bow for the whole household, from 15 to 60 pounds.",
            "The draw weight and length adjust over a very wide range with a hex key, so it fits a growing teenager and a full-size adult. Includes a rest, a three-pin sight and a small quiver.",
            "Axle to axle: 30 in\nDraw weight: 15–60 lb\nDraw length: 19–30 in\nLet-off: 75%\nHand: Right", 429.00m);
        Product(compound, "Apex 38 Target Compound", "Aurelian", 1099.00m, 3, "compound-blue", SkillLevel.Advanced, false,
            "Long, stable and precise, for indoor and 50-meter rounds.",
            "Thirty-eight inches between axles gives a generous string angle and a slow, steady float on the gold. Modules change draw length without altering the cam timing.",
            "Axle to axle: 38 in\nDraw weight: 50–60 lb\nDraw length: 27–31 in\nLet-off: 65–75%\nHand: Right");

        Product(traditional, "Warden English Longbow", "Hollow Oak", 329.00m, 7, "longbow-yew", SkillLevel.Intermediate, true,
            "A 72-inch longbow with a classic D-section and horn-style nocks.",
            "Hand-tillered from a hickory back and a warm, resinous belly wood. There’s no shelf and no arrow rest, only a leather grip and your knuckle.",
            "Bow length: 72 in\nDraw weight: 45 lb at 28 in\nHand: Either\nProfile: D-section\nString: Continuous loop");
        Product(traditional, "Fenland Flatbow", "Hollow Oak", 249.00m, 9, "longbow-dark", SkillLevel.Beginner, false,
            "A forgiving flatbow with a small shelf for new traditional archers.",
            "Wide, flat limbs spread the load and keep the draw smooth. A cut-in shelf makes it easier to learn on than a full longbow.",
            "Bow length: 68 in\nDraw weight: 30 lb at 28 in\nHand: Right\nBacking: Clear fiberglass");
        Product(traditional, "Steppe Horsebow", "Hollow Oak", 199.00m, 0, "horsebow", SkillLevel.Intermediate, false,
            "A short, fast bow for mounted archery and thumb draw.",
            "Reflexed tips store a lot of energy in a 52-inch bow. It’s light, symmetrical, and shoots from either side.",
            "Bow length: 52 in\nDraw weight: 35 lb at 28 in\nHand: Either\nGrip: Wrapped leather");

        Product(arrows, "Kestrel Carbon Arrows, 12 pack", "Straightline", 89.00m, 40, "arrows-carbon", SkillLevel.Intermediate, true,
            "Straight, light carbon shafts with bright vanes you can find again.",
            "An all-round carbon arrow for targets and 3D. Inserts are installed and 100-grain field points are included.",
            "Quantity: 12\nSpine: 500\nLength: 30 in\nStraightness: ±0.003 in\nPoints: 100 gr, screw-in");
        Product(arrows, "Range Day Aluminum Arrows, 12 pack", "Straightline", 64.00m, 32, "arrows-aluminum", SkillLevel.Beginner, false,
            "Durable club arrows that can be straightened and shot again.",
            "The standard choice for lessons and indoor leagues. The wide shaft is more likely to touch a scoring line, and pulls easily from a new target.",
            "Quantity: 12\nSpine: 1816\nLength: 29 in\nPoints: Glue-in, NIBB");
        Product(arrows, "Cedar Feathered Arrows, 6 pack", "Hollow Oak", 72.00m, 18, "arrows-wood", SkillLevel.Any, false,
            "Hand-fletched cedar shafts for traditional bows.",
            "Spined and weight-matched cedar with real turkey feathers, which fold flat as they pass the bow. Sealed with two coats of lacquer.",
            "Quantity: 6\nSpine: 40–45 lb\nLength: 31 in\nFletching: 4 in shield-cut feathers");
        Product(arrows, "Thicket Hunting Arrows, 6 pack", "Ironwood", 79.00m, 22, "arrows-hunting", SkillLevel.Advanced, false,
            "Heavier carbon shafts for compound bows, broadheads included.",
            "A heavier arrow for deep penetration. Comes with six fixed two-blade broadheads. Broadheads are razor sharp: use a wrench to fit them and carry them in a hooded quiver.",
            "Quantity: 6\nSpine: 340\nLength: 30 in\nBroadheads: 100 gr, fixed blade");
        Product(arrows, "Safe-Tip Youth Arrows, 6 pack", "Greywater", 29.00m, 45, "arrows-youth", SkillLevel.Beginner, false,
            "Soft, oversized rubber tips for supervised first shots.",
            "Fiberglass shafts with bonded rubber blunts for light youth bows under 15 pounds. Always use with adult supervision.",
            "Quantity: 6\nLength: 26 in\nMaximum draw weight: 15 lb");

        Product(targets, "122 cm Paper Target Faces, 5 pack", "Goldring", 24.00m, 60, "target-face", SkillLevel.Any, true,
            "Full-size ten-zone faces on reinforced, weather-resistant paper.",
            "Printed in the familiar gold, red, blue, black and white. A fiber backing stops tears from spreading, so each face lasts longer.",
            "Quantity: 5\nDiameter: 122 cm\nPaper: Fiber-reinforced");
        Product(targets, "Stopblock Layered Foam Target", "Goldring", 139.00m, 12, "target-cube", SkillLevel.Any, true,
            "A six-sided foam block that stops field points and broadheads.",
            "Arrows are held by friction between layers, not by force, so they pull out with two fingers. Turn the block to spread wear over all six sides.",
            "Size: 20 × 20 × 18 in\nWeight: 23 lb\nMaximum speed: 350 fps", 159.00m);
        Product(targets, "Straw Boss and Tripod Stand", "Goldring", 179.00m, 5, "target-stand", SkillLevel.Any, false,
            "A traditional coiled straw boss on a folding wooden tripod.",
            "Tightly wound and stitched straw that is kind to wooden and aluminum arrows. Keep it under cover between sessions. Not suitable for compound bows.",
            "Diameter: 80 cm\nThickness: 10 cm\nMaximum draw weight: 45 lb");

        Product(accessories, "Wayfarer Leather Hip Quiver", "Hollow Oak", 94.00m, 13, "quiver", SkillLevel.Any, true,
            "Full-grain leather with a pocket for your tab and scorecard.",
            "Sits at the hip and tilts slightly forward, so arrows are easy to reach and don’t swing when you walk. Fits belts up to two inches.",
            "Capacity: 12 arrows\nMaterial: Vegetable-tanned leather\nHand: Either");
        Product(accessories, "Three-Strap Leather Armguard", "Hollow Oak", 34.00m, 30, "armguard", SkillLevel.Any, false,
            "Forearm protection that stays put and wears in nicely.",
            "Stiff enough to stop string slap and shaped to follow the forearm. Elastic-backed buckles adjust with one hand.",
            "Length: 8 in\nFits forearms: 8–13 in");
        Product(accessories, "Clearshot Finger Tab", "Aurelian", 27.00m, 26, "finger-tab", SkillLevel.Any, false,
            "Cordovan-faced tab with an aluminum plate for a clean release.",
            "Layered leather protects your fingers and lets the string slide away evenly. The plate and finger loop adjust to your hand.",
            "Size: Medium\nHand: Right\nFace: Cordovan leather");
        Product(accessories, "Trigger Wrist Release", "Ironwood", 69.00m, 17, "release-aid", SkillLevel.Intermediate, false,
            "An index-finger release with an adjustable trigger.",
            "The jaw opens the same way every time, so the string leaves the same way every time. Trigger travel and length both adjust.",
            "Fits: Compound bows with a D-loop\nStrap: Padded, buckle closure\nHand: Either");
        Product(accessories, "Micrometer Target Sight", "Aurelian", 159.00m, 4, "sight", SkillLevel.Advanced, false,
            "Fine click adjustment for elevation and windage.",
            "Every click moves the aperture by the same small amount and stays there. The extension bar removes for travel.",
            "Extension: 9 in\nAdjustment: 0.001 in per click\nMount: Standard two-screw");
        Product(accessories, "Carbon Long Rod Stabilizer", "Aurelian", 84.00m, 10, "stabilizer", SkillLevel.Intermediate, false,
            "A stiff 28-inch rod with stackable end weights.",
            "Slows the bow’s movement while you aim and damps it after the shot. Add or remove the threaded weights until the balance feels right.",
            "Length: 28 in\nThread: 5/16-24\nEnd weights: 3 × 1 oz");
        Product(accessories, "Hardshell Bow Case", "Greywater", 119.00m, 9, "bow-case", SkillLevel.Any, false,
            "Crush-resistant case with foam lining and lockable latches.",
            "Deep enough for a compound bow with its sight fitted, or a takedown recurve with its limbs, arrows and accessories.",
            "Inside: 42 × 14 × 5 in\nLatches: 4, padlock ready\nWeight: 9 lb");
        Product(accessories, "Screw-in Field Points, 12 pack", "Straightline", 12.50m, 75, "points", SkillLevel.Any, false,
            "Machined steel points, weight-matched to one grain.",
            "Standard thread for carbon and aluminum arrows with inserts. The shape matches most broadheads in flight at short range.",
            "Quantity: 12\nWeight: 100 gr\nThread: 8-32");

        return categories;
    }

    private static void Product(
        Category category, string name, string brand, decimal price, int stock, string image, SkillLevel skill,
        bool featured, string summary, string description, string specifications, decimal? was = null) =>
        category.Products.Add(new Product
        {
            Name = name,
            Slug = SlugGenerator.Create(name),
            Brand = brand,
            Price = price,
            CompareAtPrice = was,
            StockQuantity = stock,
            ImageUrl = Image(image),
            SkillLevel = skill,
            IsFeatured = featured,
            ShortDescription = summary,
            Description = description,
            Specifications = specifications,
        });

    private static string Image(string name) => $"/images/products/{name}.svg";
}
