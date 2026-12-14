namespace Bullseye.Web.Data;

/// <summary>Sentences that <see cref="SeedReviews"/> combines. All fictional.</summary>
public static class SeedReviewText
{
    /// <summary>What reviewers of each sample product praise, and what they complain about.</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Good, string[] Bad)> Products =
        new Dictionary<string, (string[] Good, string[] Bad)>
        {
            ["Fledgling 62 Takedown Recurve"] = (
                ["The 20 pound draw is light enough to work on form without shaking.", "Bolting the limbs on by hand takes two minutes.", "My daughter was hitting the target on her first evening.", "The hardwood riser is comfortable even for smaller hands."],
                ["I outgrew the 20 pound limbs within a couple of months.", "The limb bolts worked loose until I learned to check them every session."]),
            ["Meridian 68 Olympic Recurve"] = (
                ["The carbon limbs stay smooth right through the clicker.", "Limb alignment took ten minutes and has not moved since.", "The included long rod settles the sight picture nicely.", "My 70 meter groups tightened up within a week."],
                ["The supplied sight is fine to start with but feels basic next to the rest of the bow.", "Setting the tiller took me a whole afternoon and the instructions did not help."]),
            ["Solstice 66 Club Recurve"] = (
                ["Standard limb fittings mean I can upgrade one piece at a time.", "It forgives a lazy release better than my old club bow.", "Adding a clicker and plunger was straightforward.", "It is steady in the hand, even in a breeze."],
                ["The cast riser is heavier than I expected.", "The factory string stretched a lot in the first week."]),
            ["Timberline Field Recurve"] = (
                ["At 60 inches it slips between branches on our 3D course.", "It is wonderfully quiet on release.", "Shooting straight off the shelf feels natural.", "The walnut and maple riser is beautiful in person."],
                ["At 40 pounds it is hard work over a long day.", "I get some finger pinch at my 30 inch draw because the bow is so short."]),
            ["Vantage 32 Compound"] = (
                ["There is hardly any kick when the string goes.", "The back wall is rock solid.", "Changing draw length in half-inch steps without a press saved me a shop visit.", "It holds dead steady at full draw."],
                ["It is heavy to carry up a hill once a sight and quiver are on it.", "The draw cycle is stiff at 70 pounds and took some getting used to."]),
            ["Pathfinder Adjustable Compound"] = (
                ["My son and I share it and swap settings with one hex key.", "Starting at 15 pounds let me build up slowly.", "The three-pin sight and rest were ready to go.", "It has grown with my teenager without any new parts."],
                ["The included quiver rattles.", "The pins on the bundled sight are a bit dim in the evening."]),
            ["Apex 38 Target Compound"] = (
                ["The sight floats slowly around the gold instead of jumping.", "The string angle at 38 inches is very comfortable on the face.", "Swapping modules did not touch the cam timing at all.", "My indoor average went up in the first month."],
                ["It is too long for my usual bow case.", "For this price I expected a spare module in the box."]),
            ["Warden English Longbow"] = (
                ["The tiller is even and the limbs bend like a proper longbow.", "The leather grip sits exactly where it should.", "It throws a heavy wooden arrow with real authority.", "People at the club keep asking to try it."],
                ["Shooting off the knuckle hurts until you buy a glove.", "Mine took a little string follow after the first month."]),
            ["Fenland Flatbow"] = (
                ["The small shelf made the move from recurve to traditional easy.", "At 30 pounds I can shoot it all afternoon.", "The wide limbs draw smoothly with no stacking.", "It is very forgiving when my release is not."],
                ["It is slow compared to my recurve, so expect a high arc at distance.", "The grip is plain and gets slippery in the heat."]),
            ["Steppe Horsebow"] = (
                ["It is quick and light, perfect for moving targets.", "It works equally well with a thumb ring from either side.", "The wrapped leather grip stays put when my hands sweat.", "There is so much speed in such a short bow."],
                ["Stringing it the first time took two people and some nerve.", "The short length is unforgiving of a sloppy release."]),
            ["Kestrel Carbon Arrows, 12 pack"] = (
                ["I spun all twelve and could not find a wobble.", "The bright vanes are easy to spot in long grass.", "Inserts and points were already fitted, so I shot them the same day.", "They group noticeably tighter than my old mixed set."],
                ["Two vanes peeled off in the first week.", "They were a touch long for my draw, so budget for cutting."]),
            ["Range Day Aluminum Arrows, 12 pack"] = (
                ["The fat shafts catch lines indoors.", "I bent one, straightened it, and it still flies true.", "They pull out of the butt without a struggle.", "They are ideal for beginner sessions."],
                ["They bend if they clatter together in the gold.", "They drop quickly beyond 30 meters."]),
            ["Cedar Feathered Arrows, 6 pack"] = (
                ["They smell amazing when you open the box.", "The feathers fold flat and never kick off my knuckle.", "Their weights were within a few grains of each other.", "The lacquer has held up well to damp grass."],
                ["One snapped just behind the point in the second week.", "Feathers and rain do not mix, so keep them covered."]),
            ["Thicket Hunting Arrows, 6 pack"] = (
                ["The heavier shaft is quiet and hits hard.", "With matching field points they land in the same spot.", "The shafts have not cracked or splintered.", "The broadheads came properly sharp."],
                ["You only get broadheads, so buy field points for practice.", "They are too heavy for my lighter bow and drop a lot at 40 yards."]),
            ["Safe-Tip Youth Arrows, 6 pack"] = (
                ["The big rubber tips put my mind at rest when the kids are shooting.", "The children have not managed to break one yet.", "They fly straighter than any toy arrow we have tried.", "They are the perfect length for my eight-year-old."],
                ["They bounce off our foam target instead of sticking.", "One tip came loose and needed glue."]),
            ["122 cm Paper Target Faces, 5 pack"] = (
                ["The fiber backing really does stop tears from spreading.", "The colors are crisp and easy to see at distance.", "One face lasted a whole club weekend.", "They stayed in one piece through a wet morning."],
                ["They arrive tightly rolled and take a day to lie flat.", "The gold wore out long before the rest of the face."]),
            ["Stopblock Layered Foam Target"] = (
                ["Arrows come out with two fingers, as promised.", "Turning it round spreads the wear, and it still looks new.", "It stopped everything my 60 pound compound threw at it.", "Broadheads come out clean."],
                ["At 23 pounds it is a chore to carry to the far end of the yard.", "It left black marks on my shafts for the first few sessions."]),
            ["Straw Boss and Tripod Stand"] = (
                ["It is so gentle on my wooden arrows.", "The tripod folds flat and fits in the car.", "The coiled straw is wound really tight.", "It looks wonderful set up on the lawn."],
                ["It sheds straw everywhere for the first week.", "It got heavy after one night out in the rain, so cover it."]),
            ["Wayfarer Leather Hip Quiver"] = (
                ["The leather is thick and already wearing in nicely.", "My arrows do not swing around when I walk.", "The pocket fits a tab, a pencil and a scorecard.", "The tilt makes it easy to reach an arrow without looking."],
                ["The leather is very stiff for the first few weeks.", "Twelve arrows is a squeeze if your vanes are tall."]),
            ["Three-Strap Leather Armguard"] = (
                ["No more bruises on my forearm.", "I can do up the buckles with one hand.", "It follows the shape of my arm and never slides.", "The leather is softening beautifully."],
                ["It gets warm in summer because it does not breathe.", "On my thin arm the top strap is on its last hole."]),
            ["Clearshot Finger Tab"] = (
                ["The string leaves so cleanly now.", "The plate gives me the same anchor every time.", "I shot 150 arrows in a day without sore fingers.", "The finger loop adjusts in seconds."],
                ["The face needed a couple of hundred arrows to break in.", "The medium runs small, so it was tight on my hand."]),
            ["Trigger Wrist Release"] = (
                ["The trigger breaks cleanly every time.", "Setting the travel and length took one small key.", "The padded strap is comfortable over a full round.", "It cured my habit of punching the shot."],
                ["The trigger came far too light and surprised me, so adjust it first.", "The buckle digs in when I wear it over a jacket."]),
            ["Micrometer Target Sight"] = (
                ["Every click is firm and lands in the same place.", "My marks have not shifted since I set them.", "The extension bar comes off for travel in seconds.", "Windage changes are precise enough to matter."],
                ["The numbers on the scale are tiny.", "It is heavier than my old sight, so I had to rebalance the bow."]),
            ["Carbon Long Rod Stabilizer"] = (
                ["My aim stopped wandering as soon as I fitted it.", "I like being able to add one ounce at a time.", "It takes the buzz out of the shot.", "It is stiff, with no wobble at the tip."],
                ["An end weight unscrewed itself mid-round, so use a rubber washer.", "The finish scratches easily on gravel."]),
            ["Hardshell Bow Case"] = (
                ["It came through two flights without a mark on the bow.", "There is room for my compound with the sight still on.", "The foam holds everything in place.", "The latches close firmly and take a padlock."],
                ["It is bulky in a small car.", "The foam layout left no good spot for my stabilizer."]),
            ["Screw-in Field Points, 12 pack"] = (
                ["I weighed all twelve and they matched to the grain.", "The threads are clean and they screw in smoothly.", "They hit where my broadheads hit.", "They have shrugged off a few stones so far."],
                ["They work loose if you do not check them every end.", "The tips blunted quickly on our gravel-backed range."]),
        };

    /// <summary>The same for everything in a category, so that the few sentences about one product do not repeat as often.</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Good, string[] Bad)> Categories =
        new Dictionary<string, (string[] Good, string[] Bad)>
        {
            ["Recurve Bows"] = (
                ["It draws smoothly all the way back to my chin.", "The finish looks better in person than in the photos.", "Putting it together after practice and packing it away is quick.", "I can feel when I do something wrong, which is what I wanted.", "It is balanced enough that my bow arm lasts the whole session.", "The arrow leaves with a soft thump and no twang.", "The grip fills my hand without forcing it into one position.", "After a month of shooting, the brace height has stayed where I set it.", "I went from scattered arrows to proper groups with it.", "The limbs line up straight every time I set it up."],
                ["It came without a stringer, and you really need one.", "The manual is two thin pages.", "There was a small scratch on the lower limb.", "I had to wax the string before the first session.", "It was louder than I like until I adjusted the brace height."]),
            ["Compound Bows"] = (
                ["The let-off makes it easy to take my time over the aim.", "My shop only had to make small changes before I shot it.", "The cams roll over without a bump.", "It put my first three arrows into a hand's width at 20 yards.", "The grip is slim and I do not twist it.", "The string has hardly stretched since I got it.", "It is quieter than the bow it replaced.", "The machining is clean, with no sharp edges anywhere.", "After a few hundred shots, nothing has come loose.", "The markings for the settings are easy to follow."],
                ["I would have liked a wrist sling in the box.", "The paint marks if you lean it on gravel.", "Adjusting it without the manual is guesswork.", "The grip feels cold in winter.", "It took two visits to the shop until it was tuned to my arrows."]),
            ["Traditional Bows"] = (
                ["Nothing to adjust and nothing to break: I string it and shoot.", "No two look the same, and mine has lovely grain.", "It weighs next to nothing on a long walk.", "It taught me more about my release than any lesson.", "It draws evenly from start to finish.", "The string fits the nocks well and has not frayed.", "Shooting it feels like a different sport, in the best way.", "It took me a hundred arrows to trust my eye, and then it clicked.", "The workmanship around the nocks is very neat.", "It is the bow I grab when I just want to relax."],
                ["It needs warming up with a few half draws in cold weather.", "My modern arrows did not suit it, so plan for new ones.", "There was a rough spot near the grip that I sanded down.", "Without a sight, the first weeks were humbling.", "I could not find out which wax to use on it."]),
            ["Arrows"] = (
                ["The nocks click onto my string with just the right grip.", "All of them fly the same, so I can blame only myself.", "The fletching is glued on straight and clean.", "After a month of practice, I still have the full set.", "They arrived well protected, without a single bent one.", "They are easy to tell apart from everyone else's at the target.", "I noticed the difference on the first end.", "The shafts wipe clean without scratching.", "They suit my bow perfectly after I checked the arrow finder.", "I keep a second set in my bag now."],
                ["One nock was loose out of the box.", "Spare nocks should be included.", "The print on the shaft rubbed off quickly.", "I would have liked a choice of fletching colors.", "I lost one in the grass on the first day, which is hardly their fault."]),
            ["Targets"] = (
                ["It was ready to use within minutes.", "It held up through a whole season of weekend practice.", "The whole family uses it.", "I could finally practice at home.", "Our club bought the same one after trying mine.", "It is easy to see where the arrows land.", "It is exactly the size in the description.", "It has had a few hundred arrows and is still going.", "It makes practice in the yard feel like a proper range.", "Putting it away after practice takes a moment."],
                ["The packaging was torn when it arrived.", "The middle wears out first, so move your aim around.", "It needs a dry place to be stored.", "There were no instructions at all.", "I should have bought a spare at the same time."]),
            ["Accessories"] = (
                ["It fits in my kit bag next to everything else.", "It looks good after months of use.", "It replaced something twice the price.", "I forget it is there while I shoot, which is what I want.", "The quality of the small parts surprised me.", "It survived being dropped on concrete.", "Everyone at the club asked where I got it.", "It worked straight out of the box.", "It is clearly made by someone who shoots.", "It made my routine before each shot simpler."],
                ["It only comes in one color.", "The instructions are in tiny print.", "It smelled of packaging for a few days.", "A small bag to keep it in would have been nice.", "It took a few sessions until it felt natural."]),
        };

    public static readonly string[] Loved =
    [
        "I could not be happier with this.", "This is the best archery purchase I have made in a long time.", "Exactly what I was hoping for.",
        "I was on the fence, and I am glad I went for it.", "My coach recommended this and was right.", "It was worth every Buck.",
        "Really impressed so far.", "This is now a favorite of mine.", "I liked it so much that I bought a second as a gift.",
        "Everything about this feels well made.", "I have tried three others, and this is the one I kept.", "This does the job, and then some.",
        "This is better than I expected at the price.", "A friend let me try theirs and I ordered my own that night.", "I have no complaints at all.",
        "My order arrived quickly and well packed.", "I looked at this for weeks and should have bought it sooner.", "This is a real step up from what I had.",
    ];

    public static readonly string[] Liked =
    [
        "This is a solid choice overall.", "I am very pleased with this, with one small reservation.", "Good quality for the money.",
        "This is nearly perfect for what I need.", "I like this a lot.", "Dependable and simple to live with.", "This does what the description says.",
        "I would give four and a half stars if I could.", "This took a session to get used to, and now I enjoy it.", "Well made and sensibly priced.",
    ];

    public static readonly string[] Mixed =
    [
        "This is fine, but it did not wow me.", "I have mixed feelings about this one.", "Decent, with a few rough edges.",
        "This is about average for the price.", "There is a good product in here somewhere.", "This works, but I expected a little more.",
        "Some things I like, some I do not.", "This is okay for occasional use.",
    ];

    public static readonly string[] Disliked =
    [
        "This was not for me.", "I wanted to like this, but I could not.", "I am disappointed after the good reviews.",
        "I had higher hopes.", "I ended up going back to my old setup.", "This did not work out in my case.",
        "I would not buy this again.", "This let me down on an important weekend.",
    ];

    public static readonly string[] Context =
    [
        "I shoot twice a week at an indoor club.", "I am only six months into the sport.", "I have been around archery for over twenty years.",
        "We shoot in the backyard most weekends.", "I got back into archery after a long break.", "I coach juniors on Saturdays.",
        "I like to try gear before big events.", "I am getting ready for my first competition season.", "I practice after work, so I need gear that is quick to set up.",
        "This was a birthday present from my partner.", "I shoot outdoors in all sorts of weather.", "I ordered this after a recommendation at our small club.",
        "Our whole family has taken up archery.", "I travel to a tournament about once a month.", "I keep a careful log of everything I shoot with.",
        "I usually take weeks to decide on anything.", "I am picky about equipment.", "I shoot a few hundred arrows each week.",
    ];

    public static readonly string[] Recommend =
    [
        "Highly recommended.", "I would buy this again without thinking.", "My clubmates have started ordering the same.", "Do not hesitate.",
        "A permanent part of my kit now.", "Full marks from me.", "I look forward to every session now.", "It is hard to imagine going back.",
        "Great value.", "Thank you, Bullseye.", "I will be back for more.", "A bullseye in every sense.",
    ];

    public static readonly string[] Shrug =
    [
        "Good enough for now.", "Ask around at your club before you buy.", "I might feel differently after another season.",
        "Wait for a sale.", "Beginners may not mind.", "Usable, just not special.",
    ];

    public static readonly string[] Regret =
    [
        "I am looking for something else.", "Think about what you need before you order.", "Someone else may get on better with this.",
        "I have passed mine on to a friend.", "I would spend a little more next time.", "I hope the next version fixes this.",
    ];

    public static readonly string[] LovedTitles =
    [
        "Right on target", "Better than expected", "Love it", "Hits the mark", "Could not be happier", "Brilliant", "Best purchase this year",
        "Worth every Buck", "Exactly what I needed", "Gold standard", "Superb quality", "So glad I bought this", "A real upgrade", "Perfect for me",
        "Ten out of ten", "Just buy it", "My new favorite", "Excellent", "Great from day one", "Straight into the gold",
    ];

    public static readonly string[] LikedTitles =
    [
        "Very good", "Solid choice", "Nearly perfect", "Good value", "Happy with this", "Really good, not quite perfect", "Dependable",
        "Well made", "Just outside the gold", "Does the job well", "Glad I got it", "Would recommend",
    ];

    public static readonly string[] MixedTitles =
    [
        "It is okay", "Mixed feelings", "Average", "Good and bad", "Decent, not great", "Expected a bit more", "In the blue ring", "Fine for the price",
    ];

    public static readonly string[] DislikedTitles =
    [
        "Not for me", "Disappointed", "Missed the target", "Expected better", "Would not buy again", "Off the mark", "Let down", "Not worth it for me",
    ];

    public static readonly string[] FirstNames =
    [
        "Amara", "Mateo", "Ingrid", "Kenji", "Priya", "Declan", "Fatima", "Oskar", "Leilani", "Tomasz", "Nia", "Rafael", "Sienna", "Hiro", "Zainab",
        "Callum", "Mei", "Andres", "Freya", "Kwame", "Anika", "Luca", "Yara", "Elias", "Noor", "Bridget", "Samir", "Tova", "Dmitri", "Imani",
        "Wesley", "Carmen", "Arjun", "Maeve", "Tariq", "Elena", "Jonah", "Aiyana", "Henrik", "Rosa",
    ];

    public static readonly string[] LastNames =
    [
        "Okafor", "Reyes", "Lindqvist", "Tanaka", "Nair", "Byrne", "Haddad", "Novak", "Kealoha", "Wojcik", "Mensah", "Castillo", "Archer", "Sato",
        "Ibrahim", "Fletcher", "Zhang", "Moreno", "Bowman", "Osei", "Sharma", "Ricci", "Farouk", "Underwood", "Quinn", "Vargas", "Petrov", "Jensen",
        "Achterberg", "Yazzie",
    ];
}
