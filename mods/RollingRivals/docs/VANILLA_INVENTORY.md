# Vanilla inventory for RR

Generated in game on 2026-12-01 by the MechChef scenario `rr-inventory` (Automation: Phase 2 loaded too), from the test hook `RollingRivals.Inventory.VanillaInventory.Report`, which reads GameData and applies RR's own rules. To regenerate after a game update or a rule change: run that scenario and copy the `markdown` field of its `json/inventory.json` below this introduction.

How to read it:

- **Verdict** comes from `src/Economy/ShopRules.cs`, the same function the match's shop filter uses: Keep, Remove (with the rule that removed it), or Reskin (kept; its look changes in milestone H: the plate stack becomes the to-go box dispenser). Rules are read from each appliance's GameData; explicit overrides by ID are in `ShopRules.ForceRemove` / `ForceKeep` (one so far: the plate rack, which only exists for washing up).
- **Hob and bins carry short-range table effects** (`CTableModifier`, tile range 2; "Decreased patience", "Increased mess" on the hatch indicator). They only reach their own truck's hatch (two teams' kitchens are 5 tiles apart and rings are empty by day), and `ApplyWindowPatience` cancels the table modifier's effect on the window bar's length, so they stay. Nothing kept can reach another truck: the summary's count of such appliances is checked to be 0.
- **Kit** is the truck's unpacked starting kit (`src/Economy/StartingKits.cs`): the to-go dispenser, counter, hob and bin, then what the dish needs that those don't cover. **Fits** means the kit fits the truck's 11 kit tiles (`RrTruckSpace.KitTiles`). **Seasonal** is the explicit list in `RecipePool` (the Christmas dishes) or a kit appliance restricted to a season.
- **Dish variants** (v0.2.1-C): each pool dish's main-course options as vanilla stores them (ItemGroup sets, the card dishes that unlock ingredients for them, extras) and the opt-in variants RR derives from them (`src/Recipes/DishVariants.cs`), with the providers each needed item has.
- **In pool**: a base dish of 1 to 3 stars, unlockable, not seasonal, not modded, with a main course, whose kit fits. **In pool with dessert bases**: the same with `poolIncludesDessertBases` on (dessert-only base dishes; an open user question).

## Summary

- Appliances: 462, of which 193 can be bought (or bought as an upgrade).
- Verdicts over all appliances: Keep 342, Remove 116, Reskin 4. Purchasable ones kept that could reach another truck: 0. Tables kept: 0.
- Automation: Phase 2 Plate Return: Remove; Garbage Disposal: Remove.
- Starting kit capacity per truck: 11 appliances.
- Recipe pool: 10 dishes; 12 with dessert-only base dishes.

## Base dishes

| ID | Name | Stars | Unlockable | Main course | Seasonal | Kit size | Fits | In pool | In pool with dessert bases | Menu | Kit |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| -1528287489 |  (Birthday Cake) | 0 | no | yes | no | 7 | yes | no | no | Cake Slice(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Flour[Flour], Sink - Starting[Water] |
| -1778969928 | Burgers (Burger - Base) | 1 | yes | yes | no | 7 | yes | yes | yes | Burger - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Burger Buns[Burger Bun], Source - Burger Patty[Burger Patty - Raw] |
| -959076098 | Steak (Steak - Base) | 1 | yes | yes | no | 6 | yes | yes | yes | Steak - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Meat[Meat] |
| 16318784 | Coffee (Coffee - Base Dessert) | 1 | yes | no | no | 6 | yes | no | yes | Coffee Cup - Coffee(Dessert) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Coffee Machine |
| 670300431 |  (Roast Meat) | 1 | no | no | no | 6 | yes | no | no |  | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Item Source[Roast Leg - Raw] |
| 1551533879 | Turkey (Turkey Base) | 1 | yes | yes | yes | 7 | yes | no | no | Turkey - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Turkey[Turkey - Ingredient] |
| -133939790 | Pies (Pie - Base) | 2 | yes | yes | no | 8 | yes | yes | yes | Pie - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Meat[Meat], Source - Flour[Flour] |
| -2075899 | Breakfast (Breakfast - Base) | 2 | yes | yes | no | 7 | yes | yes | yes | Breakfast - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Flour[Flour] |
| 506626805 | Tacos (Tacos - Base) | 2 | yes | yes | no | 8 | yes | yes | yes | Taco - Individual(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Mince[Mince], Provider - Taco Tray[Taco Tray], Provider - Tortilla[Tortilla] |
| 550743424 | Pizza (Pizza - Base) | 2 | yes | yes | no | 10 | yes | yes | yes | Pizza - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Oil[Oil], Source - Cheese[Cheese], Source - Tomato[Tomato], Source - Flour[Flour] |
| 1356267749 | Salad (Salad - Base) | 2 | yes | yes | no | 7 | yes | yes | yes | Salad - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Lettuce[Lettuce], Source - Tomato[Tomato] |
| 1626323920 | Hot Dogs (Hotdog - Base) | 2 | yes | yes | no | 8 | yes | yes | yes | Hotdog - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Ketchup[Condiment - Ketchup], Source - Hotdog Bun[Hotdog Bun], Source - Hotdog[Hotdog - Raw] |
| 1743900205 | Fish (Fish - Base) | 2 | yes | yes | no | 7 | yes | yes | yes | Fish - Blue Plated(Main) Fish - Pink Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Fish 2[Fish - Pink Raw], Source - Fish[Fish - Blue Raw] |
| -1974675533 | Spaghetti II: Extra Starch (Pomodoro - Extra Starch) | 3 | no | no | no | 5 | yes | no | no |  | Plate Stack - Starting, Countertop, Hob, Bin, Countertop |
| -1115351824 | Cake Batter (Cake Batter (Recipe Only)) | 3 | no | no | no | 5 | yes | no | no |  | Plate Stack - Starting, Countertop, Hob, Bin, Countertop |
| -1081939710 | Cake Flavour - Chocolate (Cake Flavour - Chocolate) | 3 | no | no | no | 6 | yes | no | no |  | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Chocolate[Chocolate] |
| 544487102 | Fajitas (Fajitas - Base) | 3 | yes | yes | no | 9 | yes | yes | yes | Fajita - Steak - Cooked(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Frying Pan[Frying Pan], Source - Lettuce[Lettuce], Provider - Tortilla[Tortilla], Source - Meat[Meat] |
| 934171642 | Sundaes (Ice Cream Sundaes - Base) | 3 | yes | no | no | 7 | yes | no | yes | Sundae - Default(Dessert) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Sundae Glasses[Sundae Glass], Source - Ice Cream[Ice Cream - Vanilla] |
| 1113735761 | Cakes (Cakes) | 3 | yes | no | no | 12 | no | no | no | Chocolate Flavour(Dessert) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Sugar[Sugar], Source - Cookie Tray[Cookie Tray], Source - Chocolate[Chocolate], Source - Flour[Flour], Provider - Mixing Bowls[Mixing Bowl - Empty], Source - Egg[Egg] |
| 1411587046 | Spaghetti I: Traditional Recipe (Pomodoro - Traditional) | 3 | no | no | no | 5 | yes | no | no |  | Plate Stack - Starting, Countertop, Hob, Bin, Countertop |
| 1902212503 | Cookies (Cookies) | 3 | no | no | no | 11 | yes | no | no |  | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Sugar[Sugar], Source - Cookie Tray[Cookie Tray], Source - Flour[Flour], Provider - Mixing Bowls[Mixing Bowl - Empty], Source - Egg[Egg] |
| -1272159363 | Sandwiches (Sandwich - Base) | 4 | yes | yes | no | 10 | yes | no | no | Sandwich - Default(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Oven, Source - Lettuce[Lettuce], Source - Ham[Ham - Sliced], Source - Tomato[Tomato], Source - Flour[Flour] |
| 367917843 | Dumplings (Dumplings) | 4 | yes | yes | no | 8 | yes | no | no | Dumplings - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Carrot[Carrot], Source - Meat[Meat], Source - Flour[Flour] |
| 1764920765 | Spaghetti (Pomodoro - Base) | 4 | yes | yes | no | 9 | yes | no | no | Pomodoro - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Source - Spaghetti[Spaghetti], Pot Stack[Pot], Source - Tomato[Tomato], Sink - Starting[Water] |
| -1653221873 | Stir Fry (Stir Fry - Base) | 5 | yes | yes | no | 9 | yes | no | no | Stir Fry - Plated(Main) | Plate Stack - Starting, Countertop, Hob, Bin, Countertop, Wok Stack[Wok], Source - Carrot[Carrot], Source - Broccoli[Broccoli - Raw], Source - Rice[Rice] |

## Dish variants (v0.2.1-C)

Each pool dish (dessert bases included) as vanilla stores its main-course options, and the opt-in variants RR derives from them (`Recipes/DishVariants`). Sets: `[items]min..max` with flags M mandatory, U requires unlock (a card's `CAvailableIngredient`), O ordering only. Providers: `<appliance/...>`, marked Remove/Reskin when RR doesn't keep them as they are, notInShop when not purchasable.

| ID | Dish | Mains and sets | Plain unlocks | Extras (out of scope) | Cards touching it | RR variants |
| --- | --- | --- | --- | --- | --- | --- |
| -1778969928 | Burger - Base | Burger - Plated: [Plate]1..1M [Tomato - Chopped,Onion - Chopped,Cheese - Grated]0..3U [Burger Bun,Burger Patty - Cooked]2..2 |  |  | Burger - Fresh Patties (Extra, unlockable yes, requires it): ingredients ; extras ; menu ; min Burger Bun,Plate,Egg,Meat; processes Cook,Chop ;; Burger - Cheese (Extra, unlockable yes, requires it): ingredients Burger - Plated+Cheese - Grated; extras ; menu ; min Burger Bun,Plate,Burger Patty - Raw,Cheese; processes Cook,Chop ;; Burger - Tomato and Onion (Extra, unlockable yes, requires it): ingredients Burger - Plated+Onion - Chopped, Burger - Plated+Tomato - Chopped; extras ; menu ; min Burger Bun,Plate,Tomato,Burger Patty - Raw,Onion; processes Cook,Chop | 3: Burger - Cheese:Cheese - Grated needs items Burger Bun<Source - Burger Buns>,Cheese<Source - Cheese>,Plate<Plate Stack - Weak Starting Reskin notInShop/Plate Stack - Starting Reskin notInShop/Self-Cleaning Plate Stack Remove notInShop/Auto Plater Reskin/Plate Stack Reskin>,Burger Patty - Raw<Source - Burger Patty notInShop>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Burger - Tomato and Onion:Onion - Chopped needs items Burger Bun<Source - Burger Buns>,Onion<Source - Onion>,Plate<Plate Stack - Weak Starting Reskin notInShop/Plate Stack - Starting Reskin notInShop/Self-Cleaning Plate Stack Remove notInShop/Auto Plater Reskin/Plate Stack Reskin>,Burger Patty - Raw<Source - Burger Patty notInShop>,Tomato<Source - Tomato>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Burger - Tomato and Onion:Tomato - Chopped needs items Burger Bun<Source - Burger Buns>,Onion<Source - Onion>,Plate<Plate Stack - Weak Starting Reskin notInShop/Plate Stack - Starting Reskin notInShop/Self-Cleaning Plate Stack Remove notInShop/Auto Plater Reskin/Plate Stack Reskin>,Burger Patty - Raw<Source - Burger Patty notInShop>,Tomato<Source - Tomato>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> |
| -959076098 | Steak - Base | Steak - Plated: [Plate]1..1M [Steak - Medium,Steak - Rare,Steak - Well-done]1..1 [Mushroom - Chopped,Tomato - Chopped]0..2U [Sauce - Red Portion,Sauce - Mushroom Portion]0..1U |  |  | Thin Steaks (Main, unlockable yes, requires it): ingredients ; extras ; menu Thin Steak - Plated(Main); min Meat - Thin; processes Cook ;; Steak - Topping - Mushroom (Extra, unlockable yes, requires it): ingredients Steak - Plated+Mushroom - Chopped, Thin Steak - Plated+Mushroom - Chopped, Thick Steak - Plated+Mushroom - Chopped, Boned Steak - Plated+Mushroom - Chopped; extras ; menu ; min Mushroom; processes Chop ;; Steak - Sauce - Mushroom Sauce (Extra, unlockable yes, requires it): ingredients Steak - Plated+Sauce - Mushroom Portion, Thin Steak - Plated+Sauce - Mushroom Portion, Thick Steak - Plated+Sauce - Mushroom Portion, Boned Steak - Plated+Sauce - Mushroom Portion; extras ; menu ; min Mushroom,Water,Onion,Pot; processes Cook,Chop ;; Steak - Topping - Tomato (Extra, unlockable yes, requires it): ingredients Steak - Plated+Tomato - Chopped, Thin Steak - Plated+Tomato - Chopped, Thick Steak - Plated+Tomato - Chopped, Boned Steak - Plated+Tomato - Chopped; extras ; menu ; min Tomato; processes Chop ;; Boned Steaks (Main, unlockable yes, requires it): ingredients ; extras ; menu Boned Steak - Plated(Main); min Meat - Boned; processes Cook ;; Thick Steaks (Main, unlockable yes, requires it): ingredients ; extras ; menu Thick Steak - Plated(Main); min Meat - Thick; processes Cook ;; Steak - Sauce - Red Wine Jus (Extra, unlockable yes, requires it): ingredients Steak - Plated+Sauce - Red Portion, Thin Steak - Plated+Sauce - Red Portion, Thick Steak - Plated+Sauce - Red Portion, Boned Steak - Plated+Sauce - Red Portion; extras ; menu ; min Pot,Onion,Water,Wine Bottle; processes Cook | 4: Steak - Topping - Mushroom:Mushroom - Chopped needs items Mushroom<Source - Mushroom>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Steak - Sauce - Mushroom Sauce:Sauce - Mushroom Portion needs items Pot<Pot Stack>,Onion<Source - Onion>,Mushroom<Source - Mushroom>,Water<Magic Spring notInShop/Sink - Starting Remove notInShop/Sink - Weak Starting Remove notInShop/Sink - Normal>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Steak - Topping - Tomato:Tomato - Chopped needs items Tomato<Source - Tomato>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Steak - Sauce - Red Wine Jus:Sauce - Red Portion needs items Pot<Pot Stack>,Onion<Source - Onion>,Wine Bottle<Wine Barrel notInShop/Source - Wine>,Water<Magic Spring notInShop/Sink - Starting Remove notInShop/Sink - Weak Starting Remove notInShop/Sink - Normal>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob> |
| 16318784 | Coffee - Base Dessert |  |  |  | Affogato (Dessert, unlockable yes, requires it): ingredients ; extras ; menu Affogato Item(Dessert); min Coffee Cup,Ice Cream - Vanilla; processes  ;; Extra - Milk (Extra, unlockable yes, requires it): ingredients ; extras Coffee Cup - Coffee+Milk, Latte+Milk, Tea Pot - Steeped+Milk, Iced Coffee+Milk; menu ; min Milk; processes  ;; Extra - Sugar (Extra, unlockable yes, requires it): ingredients ; extras Tea Pot - Steeped+Sugar, Coffee Cup - Coffee+Sugar, Latte+Sugar, Iced Coffee+Sugar; menu ; min Sugar; processes  ;; Coffee - Latte (Extra, unlockable yes, requires it): ingredients ; extras ; menu Latte(Dessert); min Coffee Cup,Milk; processes Fill Coffee,Froth Milk ;; Coffee - Cake Stand (Extra, unlockable yes, requires it): ingredients ; extras Coffee Cup - Coffee+Extra - Cake Stand, Latte+Extra - Cake Stand, Tea Pot - Steeped+Extra - Cake Stand, Iced Coffee+Extra - Cake Stand; menu ; min Extra - Cake Stand; processes  ;; Tea (Extra, unlockable yes, requires it): ingredients ; extras ; menu Tea Pot - Steeped(Dessert); min Tea Bag,Tea Cup,Tea Pot,Water; processes  ;; Coffee - Iced (Extra, unlockable yes, requires it): ingredients ; extras ; menu Iced Coffee(Dessert); min Coffee Cup,Ice; processes Fill Coffee | 0:  |
| -133939790 | Pie - Base | Pie - Plated: [Pie - Meat Cooked,Pie - Vegetable Cooked,Pie - Mushroom Cooked]1..1MU [Plate]1..1M | Pie - Plated+Pie - Meat Cooked |  | Pie - Mushroom (Main, unlockable yes, requires it): ingredients Pie - Plated+Pie - Mushroom Cooked; extras ; menu ; min Mushroom,Flour; processes Chop,Cook,Knead ;; Pie - Vegetable (Main, unlockable yes, requires it): ingredients Pie - Plated+Pie - Vegetable Cooked; extras ; menu ; min Flour,Carrot,Broccoli - Raw; processes Chop,Cook,Knead | 2: Pie - Mushroom:Pie - Mushroom Cooked needs items Mushroom<Source - Mushroom>,Flour<Source - Flour>; processes Knead<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X>,Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Pie - Vegetable:Pie - Vegetable Cooked needs items Carrot<Source - Carrot>,Broccoli - Raw<Source - Broccoli>,Flour<Source - Flour>; processes Knead<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X>,Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> |
| -2075899 | Breakfast - Base | Breakfast - Plated: [Plate]1..1M [Bread - Toast]1..1M [Beans - Serving,Egg - Cooked,Tomato - Chopped,Mushroom - Chopped]0..3U |  |  | Breakfast - Vegan Extras (Extra, unlockable yes, requires it): ingredients Breakfast - Plated+Tomato - Chopped, Breakfast - Plated+Mushroom - Chopped; extras ; menu ; min Tomato,Mushroom; processes Chop ;; Breakfast - Beans (Extra, unlockable yes, requires it): ingredients Breakfast - Plated+Beans - Serving; extras ; menu ; min Beans - Ingredient,Pot; processes Cook ;; Breakfast - Extras (Extra, unlockable yes, requires it): ingredients Breakfast - Plated+Egg - Cooked; extras ; menu ; min Egg; processes Cook,Chop | 4: Breakfast - Vegan Extras:Mushroom - Chopped needs items Mushroom<Source - Mushroom>,Tomato<Source - Tomato>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Breakfast - Vegan Extras:Tomato - Chopped needs items Mushroom<Source - Mushroom>,Tomato<Source - Tomato>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Breakfast - Beans:Beans - Serving needs items Pot<Pot Stack>,Beans - Ingredient<Source - Beans>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob> ;; Breakfast - Extras:Egg - Cooked needs items Egg<Source - Egg>; processes Cook<Fryer/Hob - Danger/Hob - Safe/Hob - Starting/Hob/Manual Hob>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> |
| 506626805 | Tacos - Base | Taco - Individual: [Tortilla]1..1MO [Mince - Cooked]1..1O [Lettuce - Chopped,Tomato - Chopped,Onion - Chopped,Cheese - Grated]0..4UO |  |  | Tacos - Lettuce (Extra, unlockable yes, requires it): ingredients Taco - Individual+Lettuce - Chopped; extras ; menu ; min Lettuce; processes Chop ;; Tacos - Tomato (Extra, unlockable yes, requires it): ingredients Taco - Individual+Tomato - Chopped; extras ; menu ; min Tomato; processes Chop ;; Tacos - Cheese (Extra, unlockable yes, requires it): ingredients Taco - Individual+Cheese - Grated; extras ; menu ; min Cheese; processes Chop ;; Tacos - Onion (Extra, unlockable yes, requires it): ingredients Taco - Individual+Onion - Chopped; extras ; menu ; min Onion; processes Chop | 4: Tacos - Lettuce:Lettuce - Chopped needs items Lettuce<Source - Lettuce>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Tacos - Tomato:Tomato - Chopped needs items Tomato<Source - Tomato>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Tacos - Cheese:Cheese - Grated needs items Cheese<Source - Cheese>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Tacos - Onion:Onion - Chopped needs items Onion<Source - Onion>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> |
| 550743424 | Pizza - Base | Pizza - Plated: [Pizza - Crust,Tomato Sauce]2..2M [Plate]1..1M [Mushroom - Cooked Wrapped,Onion - Cooked Wrapped]0..1U [Cheese - Wrapped Cooked]1..1M | Pizza - Plated+Pizza - Crust, Pizza - Plated+Cheese - Wrapped Cooked, Pizza - Plated+Tomato - Chopped |  | Pizza - Onion (Extra, unlockable yes, requires it): ingredients Pizza - Plated+Onion - Cooked Wrapped; extras ; menu ; min Cheese,Flour,Onion,Oil,Plate,Tomato; processes Chop,Require Oven,Knead ;; Pizza - Mushroom (Extra, unlockable yes, requires it): ingredients Pizza - Plated+Mushroom - Cooked Wrapped; extras ; menu ; min Flour,Oil,Cheese,Tomato,Plate,Mushroom; processes Chop,Require Oven,Knead | 2: Pizza - Onion:Onion - Cooked Wrapped needs items Oil<Source - Oil>,Cheese<Source - Cheese>,Onion<Source - Onion>,Plate<Plate Stack - Weak Starting Reskin notInShop/Plate Stack - Starting Reskin notInShop/Self-Cleaning Plate Stack Remove notInShop/Auto Plater Reskin/Plate Stack Reskin>,Tomato<Source - Tomato>,Flour<Source - Flour>; processes Require Oven<Oven/Oven - Weak>,Knead<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Pizza - Mushroom:Mushroom - Cooked Wrapped needs items Oil<Source - Oil>,Cheese<Source - Cheese>,Mushroom<Source - Mushroom>,Plate<Plate Stack - Weak Starting Reskin notInShop/Plate Stack - Starting Reskin notInShop/Self-Cleaning Plate Stack Remove notInShop/Auto Plater Reskin/Plate Stack Reskin>,Tomato<Source - Tomato>,Flour<Source - Flour>; processes Require Oven<Oven/Oven - Weak>,Knead<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X>,Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> |
| 1356267749 | Salad - Base | Salad - Plated: [Lettuce - Chopped]1..1M [Olive,Onion - Chopped,Tomato - Chopped]0..3U [Plate]1..1M | Salad - Plated+Tomato - Chopped |  | Salad - Potato (Main, unlockable yes, requires it): ingredients ; extras ; menu Salad - Potato Plated(Main); min Oil,Egg,Potato,Pot,Onion,Water; processes Chop,Cook ;; Salad - Toppings (Extra, unlockable yes, requires it): ingredients Salad - Plated+Olive, Salad - Plated+Onion - Chopped; extras ; menu ; min Olive,Onion; processes  ;; Salad - Apple (Main, unlockable yes, requires it): ingredients ; extras ; menu Salad - Apple Plated(Main); min Lettuce,Tomato,Plate,Apple,Nuts - Ingredient,Oil,Egg; processes Chop | 2: Salad - Toppings:Onion - Chopped needs items Onion<Source - Onion>,Olive<Source - Olive>; processes  ;; Salad - Toppings:Olive needs items Onion<Source - Onion>,Olive<Source - Olive>; processes  |
| 1626323920 | Hotdog - Base | Hotdog - Plated: [Hotdog - Cooked,Hotdog Bun]2..2 [Plate]1..1M |  | own ExtraOrderUnlocks Hotdog - Plated+Condiment - Ketchup | Hotdog - Condiment - Mustard (Extra, unlockable yes, requires it): ingredients ; extras Hotdog - Plated+Condiment - Mustard; menu ; min Condiment - Mustard; processes  | 0:  |
| 1743900205 | Fish - Base | Fish - Blue Plated: [Plate]1..1M [Fish - Blue Fried]1..1M ; Fish - Pink Plated: [Plate]1..1M [Fish - Pink Fried]1..1M |  |  | Fish - Spiny (Main, unlockable yes, requires it): ingredients ; extras ; menu Fish - Spiny Plated(Main); min Plate; processes Chop ;; Fish - Crab Cake (Main, unlockable yes, requires it): ingredients ; extras ; menu Crab - Cake Plated(Main); min Plate,Flour,Egg; processes Chop,Cook ;; Fish - Oyster (Main, unlockable yes, requires it): ingredients ; extras ; menu Fish - Oyster Plated(Main); min Plate; processes Chop ;; Fish - Fillet (Main, unlockable yes, requires it): ingredients ; extras ; menu Fish - Fillet Plated(Main); min Plate; processes Cook,Chop | 0:  |
| 544487102 | Fajitas - Base | Fajita - Steak - Cooked: [Frying Pan,Meat - Chopped Container Cooked]2..2M [Bell Pepper Chopped Cooked,Onion - Cooked Wrapped]0..2U +always Tortilla With Extras |  |  | Fajita - Sauce - Salsa (Extra, unlockable yes, requires it): ingredients ; extras Fajita - Steak - Cooked+Salsa; menu ; min Tomato,Lime,Onion; processes Chop ;; Fajita - Sauce - Guacamole (Extra, unlockable yes, requires it): ingredients ; extras Fajita - Steak - Cooked+Guacamole; menu ; min Tomato,Avocado,Lime,Onion; processes Chop ;; Fajita - Sauce - Crema (Extra, unlockable yes, requires it): ingredients ; extras Fajita - Steak - Cooked+Crema; menu ; min Milk,Lime; processes Chop ;; Fajita - Bell Pepper (Extra, unlockable yes, requires it): ingredients Fajita - Steak - Cooked+Bell Pepper Chopped Cooked; extras ; menu ; min Bell Pepper; processes Chop ;; Fajita - Onion (Extra, unlockable yes, requires it): ingredients Fajita - Steak - Cooked+Onion - Cooked Wrapped; extras ; menu ; min Onion; processes Chop ;; Fajita - Cheese (Extra, unlockable yes, requires it): ingredients Tortilla With Extras+Cheese - Grated; extras ; menu ; min Cheese; processes Chop ;; Fajita - Tomato (Extra, unlockable yes, requires it): ingredients Tortilla With Extras+Tomato - Chopped; extras ; menu ; min Tomato; processes Chop | 4: Fajita - Bell Pepper:Bell Pepper Chopped Cooked needs items Bell Pepper<Source - Bell Peppers>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Fajita - Onion:Onion - Cooked Wrapped needs items Onion<Source - Onion>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Fajita - Cheese:Cheese - Grated needs items Cheese<Source - Cheese>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> ;; Fajita - Tomato:Tomato - Chopped needs items Tomato<Source - Tomato>; processes Chop<Mixer - Heated/Mixer - Pusher/Mixer - Rapid/Mixer/Countertop/Kneading Station X> |
| 934171642 | Ice Cream Sundaes - Base |  |  |  | Ice Cream Sundaes - Giant (Dessert, unlockable yes, requires it): ingredients ; extras ; menu Sundae - Giant(Dessert); min ; processes  ;; Ice Cream Sundaes - Syrups (Extra, unlockable yes, requires it): ingredients Sundae - Default+Sundae Syrup - Chocolate Serving, Sundae - Default+Sundae Syrup - Strawberry Serving, Sundae - Giant+Sundae Syrup - Chocolate Serving, Sundae - Giant+Sundae Syrup - Strawberry Serving; extras ; menu ; min Sundae Syrup - Chocolate,Sundae Syrup - Strawberry; processes  ;; Ice Cream Sundaes - Toppings (Extra, unlockable yes, requires it): ingredients Sundae - Default+Nuts - Chopped, Sundae - Default+Cherry, Sundae - Giant+Nuts - Chopped, Sundae - Giant+Cherry; extras ; menu ; min Cherry,Nuts - Ingredient; processes Chop | 0:  |

## Appliances

Verdict: Keep, Remove (with the rule that removed it) or Reskin (kept, new look in milestone H). Shop: purchasable / as upgrade.

| ID | Name | Verdict | Reason | Shop | Price tier | Cost | Tags | Rarity | Theme | Season | Effect | Properties | Processes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| -2147057861 | Robot Mop (Robot Mop) | Keep |  | upgrade | VeryExpensive | 250 | Misc | Rare | Null | Normal |  | CSpawnMobileAppliance CAllowMobilePathing |  |
| -2146458011 | Spring Onion (Plant - Spring Onion - Starting Appliance) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CPlantAssignRandomAppliance |  |
| -2137213147 | Frying Pans (Source - Frying Pan) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -2135982034 | Brownie Tray (Source - Brownie Tray) | Keep |  | yes | Expensive | 120 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| -2135829561 |  (Bush) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -2133205155 | Sugar (Source - Sugar) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -2123542635 |  (Witch Tree) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -2122624266 |  (Contract Pedestal) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CItemHolderFilter |  |
| -2108291651 | Grease Trap (tic.automationphase2 - GreaseTrap) [mod tic.automationphase2] | Keep |  | yes | Medium | 60 | Technology | Common | Null | Normal |  | CGreaseTrap |  |
| -2108088224 | Dirty Floor Sign (Affordable Wet Floor Sign) | Remove | decor | yes | DecoCheap | 30 | Decoration | Common | Affordable | Normal |  | CGivesDecoration |  |
| -2100580689 |  (Wine Barrel) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceDrinkDispenser CItemProvider |  |
| -2092567672 | Bamboo (Source - Bamboo) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -2091039911 | Robot Mop (Robot Mop Mobile) | Keep |  | no | VeryExpensive | 250 | Misc | Rare | Null | Normal |  | CMobileAppliance CCleanAppliance CFireImmune CDoesNotOccupy |  |
| -2084684446 | Lantern (Lantern) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| -2077197906 | Pasta Sheet (Source - Lasagne Pasta Sheet) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -2070005162 | Clipboard Stand (Clipboard Stand) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| -2046940874 |  (Outdoor Movement Blocker) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| -2042103798 | Onion (Source - Onion) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -2019409936 | Table - Fancy Cloth (Table - Fancy Cloth) | Remove | table or chair | upgrade | Medium | 60 | FrontOfHouse | Rare | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage |  |
| -2001861712 | Heart Balloons (Heart Balloons) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| -1997868587 |  (Card Selector) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CItemHolder CImmovable |  |
| -1993346570 | Mop (Mop Bucket) | Keep |  | yes | Cheap | 20 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| -1992638820 | Enchanted Broom (Magic Broom Bucket) | Keep |  | no | Expensive | 120 | Misc | Rare | Null | Normal |  | CSpawnMobileAppliance CAllowMobilePathing CFireImmune |  |
| -1985766917 |  (Sleigh) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1979922052 | Chair (Ghost Chair) | Remove | table or chair | no | Free | 0 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CApplianceChair CTakesDuration CDisplayDuration |  |
| -1963699221 | Oil (Source - Oil) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemHolder CItemProvider | Chop Knead Steep Tea |
| -1949016360 |  (Projector) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| -1946127856 | Ghostly Clipboard (Ghost Clipboard) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CAutomatedInteractor CAutomatedInteractorProcessRestriction CAutomatedInteractorRandomActiveInterval |  |
| -1941237931 | Dartboard (Cosy Dartboard) | Remove | decor | yes | DecoCheap | 30 | Decoration | Uncommon | Charming | Normal |  | CMustHaveWall CGivesDecoration |  |
| -1936421857 |  (Parcel) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CFixedRotation CImmovable |  |
| -1920103064 |  (Confirm Create Text) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -1906799936 | Combiner (Combiner) | Keep |  | yes | Medium | 60 | Automation | Uncommon | Null | Normal |  | CItemHolder CAutomatedInteractor |  |
| -1889835507 | Present Stack (Decoration - Presents) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Christmas |  |  |  |
| -1879634544 | Plate Return (tic.automationphase2 - PlateReturn) [mod tic.automationphase2] | Remove | AP2 Plate Return (dishes) | no | VeryExpensive | 250 | Basic, FrontOfHouse | Common | Null | Normal |  | CPlateReturn CItemHolder CItemStorage |  |
| -1879606524 |  (Researchable Upgrade) | Remove | research or blueprint desk | no | Medium | 60 | None | Common | Null | Normal |  | CItemHolder CAcceptsResearchValue |  |
| -1873457825 | Thyme (Plant - Thyme - Prep time) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1857890774 | Freezer (Freezer) | Keep |  | upgrade | Cheap | 20 | Technology | Common | Null | Normal |  | CItemHolder CPreservesContentsOvernight | Freeze |
| -1855909480 | Expanded Bin (Bin - Expanded) | Keep |  | upgrade | Cheap | 20 | Misc | Common | Null | Normal | CTableModifier (Tiles 2) | CApplianceBin |  |
| -1848709278 | Oregano (Plant - Oregano - Extra Blueprint) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1835366879 |  (Force Witch Decor - Dining Floor) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CApplyInitialDecor |  |
| -1820794030 |  (Workshop Machine) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -1817838704 | Extra Life (Extra Life) | Keep |  | no | Expensive | 120 | None | Special | Null | Normal |  | CPreventGameOver |  |
| -1813414500 | Display Stand (Food Display Stand) | Remove | front of house (customers never come inside) | yes | Expensive | 120 | FrontOfHouse | Uncommon | Null | Normal |  | CItemHolder COrderEncourager |  |
| -1809492459 | Avocado (Source - Avocado) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1807971648 |  (Workshop Crafting Output) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CItemHolder CItemHolderFilter |  |
| -1780646993 | Illusion Wall (Illusion Wall) | Keep |  | no | Medium | 60 | Automation | Common | Null | Normal |  | CApplianceIllusionWall |  |
| -1748395084 |  (Tree - Autumn) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1735137431 | Fish (Source - Fish 2) | Keep |  | no | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CDynamicMenuProvider |  |
| -1723340146 | Robot Buffer (Robot Buffer) | Keep |  | upgrade | VeryExpensive | 250 | Misc | Rare | Null | Normal |  | CSpawnMobileAppliance CAllowMobilePathing |  |
| -1723125645 | Cookie Tray (Source - Cookie Tray) | Keep |  | yes | Expensive | 120 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| -1696198539 | Magic Spring (Magic Spring) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemProvider CItemAreaSource |  |
| -1688921160 | Table - Sharing Cauldron (Table - Sharing Cauldron) | Remove | table or chair | no | Medium | 60 | FrontOfHouse | Rare | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage CNoBadProcesses CNoTableConsumables | Cook |
| -1677597382 | Viola Flowers (Plant - Viola - Deco 3 Charming) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1673904972 |  (Grass - Autumn) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1673135814 | Ham (Source - Ham) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1632826946 | Composter Bin (Bin - Composter) | Keep |  | upgrade | Cheap | 20 | Misc | Common | Null | Normal | CTableModifier (Tiles 2) | CApplianceBin |  |
| -1628995120 | Wall Light (Cosy Wall Light) | Remove | decor | yes | DecoCheap | 30 | Decoration | Uncommon | Charming | Normal |  | CMustHaveWall CGivesDecoration |  |
| -1616825935 |  (Greenhouse Decoration) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| -1614041568 |  (Speedrun Board Visual) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| -1610332021 | Ordering Terminal (Ordering Terminal) | Remove | global effect range (reaches every truck) | yes | Medium | 60 | FrontOfHouse | Rare | Null | Normal | CTableModifier (Global) | CApplianceOrderMachine |  |
| -1609758240 | Coffee Machine (Coffee Machine) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemHolder CItemProvider | Fill Coffee |
| -1598460622 | Tea bags (Source - Tea Bags) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1573812073 | Broccoli (Source - Broccoli) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1573577293 | Workstation (Workstation) | Keep |  | upgrade | MediumCheap | 40 | Cooking | Rare | Null | Normal |  | CItemHolder | Chop Knead |
| -1555334152 |  (Flower) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1552572658 | Candles (Decoration - Candles) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  |  |  |
| -1541798751 | Mince (Source - Mince) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -1533430406 | Ice Cream (Source - Ice Cream) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider CVariableProvider |  |
| -1528441435 |  (Food Pedestal) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CItemHolderFilter |  |
| -1518462324 |  (Bedroom Outfit Selector) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CTriggerPlayerSpecificUI |  |
| -1507801323 | Thick cut meat (Source - Thick Meat) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1506824829 | Turkey (Source - Turkey) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1506601664 | Drink Tap (Beer Tap) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceDrinkDispenser CItemProvider |  |
| -1495393751 | Fast Mop (Mop Bucket - Fast) | Keep |  | upgrade | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| -1492497486 |  (Large Shed - Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1486785449 | Painting (Fancy Painting) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Uncommon | Exclusive | Normal |  | CMustHaveWall CGivesDecoration |  |
| -1474018107 |  (Item Source) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1472471467 | Stock Picture (Affordable Stock Art) | Remove | decor | yes | DecoCheap | 30 | Decoration | Uncommon | Affordable | Normal |  | CMustHaveWall CGivesDecoration |  |
| -1462602185 | Portioner (Portioner) | Keep |  | yes | Medium | 60 | Automation | Uncommon | Null | Normal |  | CItemHolder CAutomatedInteractor |  |
| -1451048989 |  (Workshop Gate) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -1448690107 | Danger Hob (Hob - Danger) | Keep |  | upgrade | Medium | 60 | Cooking | Common | Null | Normal | CTableModifier (Tiles 2) | CCatchFireOnFailure CItemHolder CCausesSpills | Cook |
| -1440053805 | Rapid Mixer (Mixer - Rapid) | Keep |  | upgrade | Medium | 60 | Automation | Uncommon | Null | Normal |  | CItemHolder | Chop Knead |
| -1434800013 | Olives (Source - Olive) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1425710426 |  (Workshop Activator) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -1424385600 |  (Mop Water - Long) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CFireImmune |  |
| -1403625488 |  (Fencing) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1383080431 | Mint (Plant - Mint - Skips in Overtime) | Remove | money or shop side channel | no | Cheap | 20 | None | Common | Null | Normal |  | CGrantsCardSkip CGrantsActionAfterDay |  |
| -1382019219 |  (Cobblestone - Autumn) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1380985631 | Banner (Christmas Banner) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Christmas |  |  |  |
| -1374072955 | Bell Peppers (Source - Bell Peppers) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1357906425 | Conveyor Mixer (Mixer - Pusher) | Keep |  | upgrade | Expensive | 120 | Automation | Uncommon | Null | Normal |  | CItemHolder CConveyPushItems CConveyCooldown | Chop Knead |
| -1353971407 | Wine (Source - Wine) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1339970600 | Tidy Plant (Formal Plant) | Remove | decor | yes | DecoCheap | 30 | Decoration | Uncommon | Formal | Normal |  | CGivesDecoration |  |
| -1339944542 | Lasagne Tray (Source - Lasagne Tray) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider CItemHolder | Chop Knead Steep Tea |
| -1324288299 |  (Mess - Customer 1) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CDisplayDuration CFireImmune CStackableMess |  |
| -1318523640 | Ghost Statue (Ghost Statue) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| -1314508999 | Heart Bunting (Heart Bunting) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  | CMustHaveWall CFixedRotation |  |
| -1311702572 | Microwave (Microwave) | Keep |  | upgrade | Expensive | 120 | Cooking | Rare | Null | Normal |  | CItemHolder CRequiresActivation CItemTransferRestrictions CIsInactive CRestrictProgressVisibility CTakesDuration CApplyProcessAfterDuration CSetEnabledAfterDuration CBreakIfBadDuration CDeactivateAtNight | Cook |
| -1304047988 |  (Greenhouse Tile) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| -1298525547 | Levitation Spot (Levitation Station Temporary Spot) | Keep |  | no | Cheap | 20 | Automation | Common | Null | Normal |  | CItemHolder CFireImmune CIsInteractive |  |
| -1291027873 |  (Alpine Ground) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1265562836 |  (Log Wall) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1260306608 |  (x Profile Editor Trigger) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -1248669347 | Counter (Countertop) | Keep |  | yes | Cheap | 20 | Basic | Common | Null | Normal |  | CItemHolder | Chop Knead Steep Tea |
| -1238047163 | Smart Grabber (Grabber - Smart) | Keep |  | upgrade | Medium | 60 | Automation | Rare | Null | Normal |  | CItemHolder CConveyCooldown CApplianceGrabPoint CConveyPushItems |  |
| -1235624607 |  (Tutorial Floor) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -1228506595 | Buffet - Platter (Buffet Counter - Prep Station) | Remove | front of house (customers never come inside) | no | Expensive | 120 | FrontOfHouse | Uncommon | Null | Normal |  | CProvidesBuffet CApplianceRequiresPathable CItemProvider CDynamicItemProvider |  |
| -1210117767 | Mandarins (Source - Mandarin) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1206142356 | Truck Paint (tic.rollingrivals - RrPaintStation) [mod tic.rollingrivals] | Keep |  | no | Free | 0 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| -1201769154 | Rice (Source - Rice) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1200192498 |  (Halloween Fog) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1180623135 | Precious Flower (Fancy Flowers) | Remove | decor | yes | DecoMedium | 60 | Decoration | Rare | Exclusive | Normal |  | CGivesDecoration |  |
| -1132411297 | Hot dog bun (Source - Hotdog Bun) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1125517450 |  (Exp Grant) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CRequiresGenericInputIndicator |  |
| -1114059052 |  (Seeded Run Visual) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| -1097889139 | Mushrooms (Source - Mushroom) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1094202280 |  (Greenhouse Water Tank) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CStatic CDisplaysWaterLevel |  |
| -1090855913 |  (Force Witch Decor - Unassigned Wall) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CApplyInitialDecor |  |
| -1082709460 |  (Rune Rock 3) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1082534766 |  (Medium Shed - Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -1068749602 | Oven (Oven) | Keep |  | yes | Medium | 60 | Cooking | Common | Null | Normal |  | CItemHolder CRequiresActivation CItemTransferRestrictions CRestrictProgressVisibility CIsInactive | Cook Require Oven |
| -1055654549 | Pumpkin (Source - Pumpkin) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -1051912790 |  (Stats Room Locked) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic CExpViewer |  |
| -1029710921 | Grabber (Grabber) | Keep |  | upgrade | Medium | 60 | Automation | Rare | Null | Normal |  | CItemHolder CConveyCooldown CApplianceGrabPoint CConveyPushItems |  |
| -1013770159 | Supplies (Supply Cabinet) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider CMustHaveWall |  |
| -1000906413 |  (Heat Selector) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | SHeatSelector |  |
| -996680732 | Counter (Item Return When Lost) | Keep |  | no | VeryCheap | 5 | None | Common | Null | Normal |  | CDestroyWhenNotHolding |  |
| -995798081 | Shoddy Table (Table - Weak Starting) | Remove | table or chair | no | Cheap | 20 | Basic | Common | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage |  |
| -975678138 | Serving Hatch (tic.rollingrivals - RrServingHatch) [mod tic.rollingrivals] | Keep | RR serving hatch (not in the shop) | no | Free | 0 | None | Common | Null | Normal |  | CItemHolder CApplianceTable CImmovable CFixedRotation CNoTableConsumables |  |
| -972644436 | Statue (Fancy Statue) | Remove | decor | yes | DecoExpensive | 100 | Decoration | Rare | Exclusive | Normal |  | CGivesDecoration |  |
| -965827229 | Extra Ketchup (Source - Ketchup) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| -957949759 | Pot Stack (Pot Stack) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -951016989 | Shoddy Starter Plates (Plate Stack - Weak Starting) | Reskin | servingware provider (to-go box dispenser) | no | Cheap | 20 | Misc | Common | Null | Normal |  | CItemProvider |  |
| -940358190 | Leftover Bags (Leftovers Bag Station) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| -923570273 |  (Rock) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -916942203 |  (Achievement View) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CAchievementTracker |  |
| -905438738 | Apples (Source - Apple) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -897970831 |  (Fire Entity) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CDestroyAfterDuration CDestroyApplianceAtNight CTakesDuration CDisplayDuration CDoesNotOccupy |  |
| -896355051 |  (Greenhouse Add Compost Station) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter CTakesDuration CDisplayDuration CAddCompostAfterDuration CHideApplianceIndicator |  |
| -877630314 | Enchanted Broom (Magic Broom) | Keep |  | no | Expensive | 120 | Misc | Rare | Null | Normal |  | CMobileAppliance CCleanAppliance CFireImmune CDoesNotOccupy |  |
| -872135723 |  (Research Exit Text) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -870467526 | Limes (Source - Lime) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -823922901 | Dish Washer (Dish Washer) | Remove | washing up (clean process) | upgrade | Medium | 60 | Plumbing | Rare | Null | Normal | CTableModifier (Tiles 2) | CRequiresActivation CIsInactive CItemTransferRestrictions CItemProvider CChangeProviderAfterDuration CChangeProviderWhenEmpty CTakesDuration CLockedWhileDuration CSetEnabledAfterDuration CDeactivateAtNight | Clean |
| -773196462 | Buffet (Buffet Counter) | Remove | front of house (customers never come inside) | yes | Expensive | 120 | FrontOfHouse | Uncommon | Null | Normal | CTableModifier (TableSet) | CProvidesBuffet CApplianceRequiresPathable CItemHolder |  |
| -771033261 |  (Large Shed) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -770041014 | Gas Override (Gas Safety Override) | Keep |  | yes | Medium | 60 | Cooking | Uncommon | Null | Normal | CApplianceSpeedModifier (Directional) |  |  |
| -762638188 | Tea pots (Source - Tea Pots) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -760874610 |  (Map Pedestal) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CItemHolderFilter |  |
| -759808000 | Frozen Prep Station (Frozen Prep Station) | Keep |  | upgrade | Medium | 60 | Misc | Common | Null | Normal |  | CItemProvider CDynamicItemProvider CPreservesContentsOvernight |  |
| -758567246 |  (Wall Piece) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| -751458770 | Robot Buffer (Robot Buffer Mobile) | Keep |  | no | VeryExpensive | 250 | Misc | Rare | Null | Normal |  | CMobileAppliance CCleanAppliance CFireImmune CDoesNotOccupy |  |
| -733956586 |  (Greenhouse Make Compost Station) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter CTakesDuration CDisplayDuration CHideApplianceIndicator CTurnPlantToCompostAfterDuration |  |
| -729493805 | Copying Desk (Blueprint Copy Desk) | Remove | research or blueprint desk | upgrade | Expensive | 120 | Office | Rare | Null | Normal | CCabinetModifier (Tiles 1) | CDeskTarget CTakesDuration CDisplayDuration CDurationRequiresDeskTarget CModifyBlueprintStoreAfterDuration |  |
| -726518258 | Bat Bunting (Bat Bunting Decoration) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  | CMustHaveWall |  |
| -720353319 |  (Builder Floor) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -712909563 | Tomato (Source - Tomato) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -707206359 |  (Red Envelope Letter) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CFixedRotation CImmovable |  |
| -703157650 | Shoddy Hob (Hob - Weak Starting) | Keep |  | no | VeryCheap | 5 | Cooking | Common | Null | Normal | CApplianceSpeedModifier (Self) | CItemHolder CCausesSpills CApplianceSpeedModifierRandomiser | Cook |
| -699333907 | Strawberries (x Source - Strawberries) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -699013948 |  (Shed Output Placeholder) | Keep |  | no | Medium | 60 | Cooking | Common | Null | Normal |  | CChristmasShedPlaceholder |  |
| -697441390 |  (Grabber - Christmap Map) | Keep |  | no | Cheap | 20 | Automation | Common | Null | Normal |  | CItemHolder CConveyPushItems CConveyCooldown CApplianceGrabPoint CImmovable CFixedRotation CPreservesContentsOvernight |  |
| -679488834 |  (Greenhouse Inbox) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolderFilter |  |
| -667884240 | Conveyor (Belt - Christmas Map) | Keep |  | no | Cheap | 20 | Automation | Common | Null | Normal |  | CItemHolder CConveyPushItems CConveyCooldown CApplianceGrabPoint CImmovable CFixedRotation CPreservesContentsOvernight |  |
| -660310536 | Cake Tin (Source - Big Cake Tin) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| -648349801 | Rug (Rug) | Remove | decor | no | Medium | 60 | Decoration | Uncommon | Null | Normal | CTableModifier (Tiles 2) |  |  |
| -636342486 | Cobwebs (Cobwebs) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  | CMustHaveWall |  |
| -626547002 |  (Kitchen Tutorial) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -621580281 | Pumpkin (Pumpkin) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| -609358791 | Fish (Source - Fish) | Keep |  | no | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CDynamicMenuProvider |  |
| -602487625 | Christmas Tree (Decoration - Tree) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Christmas |  |  |  |
| -581219245 |  (Scrap Franchise) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CTakesDuration CDisplayDuration |  |
| -571205127 | Blueprint Cabinet (Blueprint Cabinet) | Remove | research or blueprint desk | yes | Cheap | 20 | Office, BlueprintStore | Common | Null | Normal |  | CBlueprintStore CCabinetModifier |  |
| -560953757 | Ghost Scrubber (Ghost Scrubber) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CAutomatedInteractor CAutomatedInteractorProcessRestriction CAutomatedInteractorRandomActiveInterval |  |
| -557736569 | Milk Steamer (Milk Dispenser) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemHolder CItemProvider CRequiresSpecificRefresher | Froth Milk |
| -552159415 | Jasmine (Plant - Jasmine - First Day Shop) | Remove | money or shop side channel | no | Cheap | 20 | None | Common | Null | Normal |  | CGrantsFirstDayShop |  |
| -551736796 | Garbage Disposal (tic.automationphase2 - GarbageDisposal) [mod tic.automationphase2] | Remove | AP2 Garbage Disposal (washing up) | yes | Medium | 60 | Technology | Uncommon | Null | Normal |  | CGarbageDisposal CItemHolder CItemStorage CItemHolderOnlySpecificItem |  |
| -548432204 |  (Street Piece) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| -544237849 | Beehive (Beehive) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CPreventGardenDespawn COutsideOnly |  |
| -509190559 |  (Location Loader) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -488268556 |  (Internal Wall Piece) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| -484165118 | Meat (Source - Meat) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -483535085 |  (Nameplate) | Keep |  | no | Free | 0 | None | Common | Null | Normal |  | CFixedRotation CImmovable CRenameRestaurant CRequiresGenericInputIndicator CUserGeneratedContentInput |  |
| -471813067 | Extra Soy Sauce (Source - Soy Sauce) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| -471643137 | Flower Arch (Flower Arch) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| -469149429 |  (Bed) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CTriggerPlayerSpecificUI COpensProfileEditor |  |
| -452101383 | Carrots (Source - Carrot) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -450635801 |  (Start Room Decoration) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -441525746 | Fireplace (Cosy Fireplace) | Remove | decor | yes | DecoExpensive | 100 | Decoration | Uncommon | Charming | Normal |  | CMustHaveWall CGivesDecoration |  |
| -441141351 |  (Manual Hob) | Keep |  | no | Cheap | 20 | Cooking | Uncommon | Null | Normal | CTableModifier (Tiles 2) | CItemHolder | Cook |
| -404095277 |  (Contract Source) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CItemHolderFilter |  |
| -400359294 |  (Rune Rock 2) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -395285279 | Tarragon (Plant - Tarragon - Recycle Blueprints) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -380823608 | Tinsel (Decoration - Tinsel) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Christmas |  | CMustHaveWall |  |
| -379172217 | Witch Shelf (Decoration - Shelf) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  | CMustHaveWall CFixedRotation |  |
| -374077567 |  (Mess - Customer 2) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CDisplayDuration CFireImmune CStackableMess CMessDetails |  |
| -372462424 |  (Cobblestone) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -364231730 |  (Advanced Build Loadout Crane In Game) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CRequiresGenericInputIndicator CDestroyApplianceAtDay CImmovable |  |
| -349733673 | Safety Hob (Shed - Magic Everything) | Remove | washing up (clean process) | no | Medium | 60 | Cooking | Common | Null | Normal |  | CItemHolder CNoBadProcesses CImmovable CFixedRotation CHideHeldProgressIndicator | Clean Chop Cook Knead Fill Coffee |
| -342718019 |  (Garage Divider) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| -331651461 | Grabber - Rotating (Grabber - Rotatable) | Keep |  | upgrade | Medium | 60 | Automation | Rare | Null | Normal |  | CItemHolder CConveyCooldown CApplianceGrabPoint CConveyPushItems CConveyPushRotatable |  |
| -326328571 | Piano (Piano) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal | CTableModifier (Room) |  |  |
| -315287689 | Cupcake Tray (Source - Cupcake Tray) | Keep |  | yes | Expensive | 120 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| -307800946 |  (Witch Cobblestone) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -302306254 | Wreath (Decoration - Wreath) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Christmas |  | CMustHaveWall |  |
| -292467039 | Enchanting Desk (Enchanting Desk) | Remove | research or blueprint desk | no | MediumCheap | 40 | Office, BlueprintUpgrader | Common | Null | Normal | CCabinetModifier (Tiles 1) | CCountsAsBlueprintImprover CDeskTarget CTakesDuration CDisplayDuration CDurationRequiresDeskTarget CModifyBlueprintStoreAfterDuration CDeskRequiresEnchantment CEnchantBlueprintAfterDuration |  |
| -272437832 | Discount Desk (Blueprint Discount Desk - Old) | Remove | research or blueprint desk | no | Expensive | 120 | Office | Rare | Null | Normal |  | CApplianceDeskIterate CGrantsShopDiscount |  |
| -266993023 | Starter Sink (Sink - Starting) | Remove | washing up (clean process) | no | Cheap | 20 | Basic, Plumbing | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CItemProvider CCausesSpills CApplianceSinkBin | Clean |
| -262439022 |  (Rack) | Remove | plate rack (washing up) | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemStorage CFixedRotation |  |
| -246383526 | Specials Terminal (Ordering Terminal - Special Offers) | Remove | front of house (customers never come inside) | upgrade | Medium | 60 | FrontOfHouse | Rare | Null | Normal |  | CApplianceOrderMachine |  |
| -233558851 |  (Garage Decorations) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| -232172209 |  (Food Pedestal - Fixed) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CItemHolderFilter |  |
| -217313684 | Mixing Bowls (Provider - Mixing Bowls) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -215543585 | Butter (Source - Butter) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -214921468 |  (Alpine Tree) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -214126192 | Wash Basin (Sink - Large) | Remove | washing up (clean process) | upgrade | Medium | 60 | Plumbing | Rare | Null | Normal | CTableModifier (Tiles 2) | CItemProvider CChangeProviderAfterDuration CChangeProviderWhenEmpty CTakesDuration CDisplayDuration CDurationRequiresProvider CCausesSpills CApplianceSinkBin | Clean |
| -203679687 | Metal Table (Table - Cheap Metal) | Remove | table or chair | upgrade | Medium | 60 | FrontOfHouse | Rare | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage |  |
| -194750543 |  (Halloween Pillar) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -184765154 |  (Lake Ground) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -182748008 | Spaghetti (Source - Spaghetti) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -148578487 |  (Contracts Room Locked) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| -121110359 |  (Advanced Build Loadout Crane) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CRequiresGenericInputIndicator |  |
| -119593913 | Pumpkin Stack (Decoration - Pumpkin Stack) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  |  |  |
| -117356585 | Extra Mustard (Source - Mustard) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| -117339838 | Cheese (Source - Cheese) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -101564005 |  (Broken Entity) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CDoesNotOccupy |  |
| -89571330 |  (Turbo Wall Piece) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| -78023961 | Lavender (Plant - Lavender - Deco 3 Formal) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| -74499940 | Pickle (Source - Pickle) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| -71664252 | Birthday Banner (Birthday Banner) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| -70663877 |  (Witch Outdoor Candle) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -68388422 |  (Halloween Floor) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| -63118559 | Hosting Stand (Host Stand) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemHolder CApplianceHostStand |  |
| -62256073 |  (x Bedroom Colour Selector) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CColourSelector |  |
| -60938940 | Bookings Stand (Host Stand - Bookings) | Remove | front of house (customers never come inside) | no | Medium | 60 | None | Common | Null | Normal |  | CApplianceHostStand |  |
| -60168847 | Bookcase (Cosy Bookcase) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Common | Charming | Normal |  | CGivesDecoration |  |
| -34659638 | Table - Simple Cloth (Table - Basic Cloth) | Remove | table or chair | upgrade | Medium | 60 | FrontOfHouse | Rare | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage |  |
| -26827118 | Upgrade Kit (Upgrade Kit) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| -17368064 |  (Colouring Book Stand) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemProvider |  |
| -13481890 | Candelabra (Fancy Candelabra) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Common | Exclusive | Normal |  | CGivesDecoration |  |
| -5840756 | Tortillas (Provider - Tortilla) | Keep |  | yes | Medium | 60 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| -4737636 | Fairy Lights (Fairy Lights) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Christmas |  | CMustHaveWall |  |
| -3721951 | Bar Table (Table - Bar) | Remove | table or chair | upgrade | VeryCheap | 5 | FrontOfHouse | Rare | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemHolder CItemStorage CNoAttachedBonuses CHolderFirstIfStorage CTablePrioritiseCorrectGroups |  |
| 29164230 | Pouch of Holding (Pouch of Holding Stand) | Keep |  | no | Expensive | 120 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| 31731938 |  (Mess - Kitchen 1) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CDisplayDuration CStackableMess |  |
| 34773971 |  (Mess - Kitchen 3) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CDisplayDuration CMessDetails |  |
| 44541785 | Potato (Source - Potato) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 50273892 |  (Witch Ground) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 115181910 | Skeleton (Skeleton) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| 116617378 | Seed (Plant - Seedling) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 119166501 | Levitation Station (Levitation Station) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CCreatesTemporaryAppliances |  |
| 120342736 | Milk (Source - Milk) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 136867583 | Fast Food Terminal (Ordering Terminal - Fast Food) | Remove | front of house (customers never come inside) | no | Medium | 60 | FrontOfHouse | Rare | Null | Normal | CTableModifier (-) | CApplianceOrderMachine |  |
| 142298503 | Friends Poster (Friends Poster) | Remove | decor | no | Free | 0 | Decoration | Common | Null | Normal |  | CMustHaveWall CFixedRotation |  |
| 143484231 | Cupcake Stand (Source - Cake Stand) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| 147181555 |  (Mess - Customer 3) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CDisplayDuration CFireImmune CMessDetails |  |
| 148543530 | Cherries (Source - Cherry) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 161402590 |  (Tutorial Trigger) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CTriggerTutorial CRequiresGenericInputIndicator |  |
| 174737401 |  (Garage Shelf) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter |  |
| 179021494 | Shoddy Oven (Oven - Weak) | Keep |  | no | Medium | 60 | Cooking | Common | Null | Normal |  | CItemHolder CRequiresActivation CItemTransferRestrictions CRestrictProgressVisibility CIsInactive | Cook Require Oven |
| 188952245 |  (Flower Spawn) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CGardenSpawn |  |
| 199496276 |  (Loading Bay Decorations) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| 209074140 | Dining Table (Table - Large) | Remove | table or chair | yes | Cheap | 20 | Basic | Common | Null | Normal |  | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage |  |
| 221442949 | Flower Pot (Flower Pot) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemHolder CFlowerProvider |  |
| 230540973 | Ceiling Light (Affordable Roof Light) | Remove | decor | yes | MediumCheap | 40 | Decoration | Uncommon | Affordable | Normal |  | CGivesDecoration |  |
| 230848637 | Work Boots (Shoe Rack - Work Boots) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CShoeSelector |  |
| 235355384 | Bananas (Source - Bananas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 235423916 | Serving Boards (Serving Board Stack) | Keep |  | yes | Cheap | 20 | Misc | Common | Null | Normal |  | CItemProvider |  |
| 238041352 | Booking Desk (Booking Desk) | Remove | money or shop side channel | yes | Free | 0 | FrontOfHouse | Common | Null | Normal |  | CAccelerateTimeAfterDuration CTakesDuration CDisplayDuration CDurationRequirement |  |
| 239366585 | Cherry Blossom (Plant - Cherry Blossom - Deco 3 Affordable) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 245231715 | Rosemary (Plant - Rosemary - Starting Money) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 260380903 |  (Turbo Wall Piece Half) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| 267288096 | Magic Apple Tree (Poison Apple Tree) | Remove | front of house (customers never come inside) | no | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemHolder CItemProvider CFillAtInterval |  |
| 268640447 |  (Workshop Crafting Slot) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CItemHolder CItemHolderFilter |  |
| 269523389 | Bone-in Meat (Source - Boned Meat) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 269955775 | Rose (Plant - Rose - Deco 3 Exclusive) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 286909233 |  (Garage Inbox) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolderFilter |  |
| 295017434 |  (Greenhouse Compost Heap) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CStatic CDisplaysCompostLevel |  |
| 303858729 | Christmas Crackers (Source - Christmas Cracker) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 307023830 | Starting Shower (Sink - Weak Starting) | Remove | washing up (clean process) | no | Cheap | 20 | Basic, Plumbing | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CItemProvider CCausesSpills CApplianceSinkBin | Clean |
| 310022384 |  (Loadout Pedestal) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter |  |
| 314862254 | Woks (Wok Stack) | Keep |  | yes | Medium | 60 | None | Common | Null | Normal |  | CItemProvider |  |
| 345407921 |  (Experience View) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CExpViewer |  |
| 349483235 | Fennel (Plant - Fennel - Minimum Money) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 359655899 |  (Drawing Board Visual) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| 369884364 | Safety Hob (Shed Input Placeholder) | Keep |  | no | Medium | 60 | Cooking | Common | Null | Normal |  | CChristmasShedPlaceholder |  |
| 371247235 | Neon Sign (Affordable Neon Sign 2) | Remove | decor | yes | MediumCheap | 40 | Decoration | Uncommon | Affordable | Normal |  | CMustHaveWall CGivesDecoration |  |
| 377065033 |  (Mop Water) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CFireImmune |  |
| 380220741 | Starter Plates (Plate Stack - Starting) | Reskin | servingware provider (to-go box dispenser) | no | Cheap | 20 | Misc | Common | Null | Normal |  | CItemProvider |  |
| 385684499 | Patties (Source - Burger Patty) | Keep |  | no | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 387240739 |  (Animal Fake Seat) | Remove | table or chair | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceChair |  |
| 416689423 |  (Medium Shed) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 423254987 | Preserving Station (Pickling Station) | Keep |  | no | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemHolder CCreateStorageToolAfterDuration CDisplayDuration CTakesDuration CDurationRequiresHeldItem |  |
| 434150763 | Dish Rack (Dirty Plate Stack) | Remove | provides dirty Plate - Dirty (washing up) | yes | Cheap | 20 | Plumbing | Common | Null | Normal |  | CItemProvider CDynamicItemProvider |  |
| 444566625 | Chives (Plant - Chives - Rebuy Blueprints) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 446555792 | "Specials" Menu (Specials Menu Box) | Remove | front of house (customers never come inside) | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| 458216451 |  (Greenhouse Window) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| 459840623 | Teleporter (Teleporter) | Keep |  | no | ExtremelyExpensive | 1250 | Automation | Common | Null | Normal |  | CItemHolder CApplianceGrabPoint CConveyTeleport |  |
| 477050702 |  (Seed Run Indicator) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| 477535207 |  (Force Witch Decor - Kitchen Wall) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CApplyInitialDecor |  |
| 481495292 | Starter Bin (Bin - Starting) | Keep |  | no | Cheap | 20 | Misc | Common | Null | Normal | CTableModifier (Tiles 2) | CApplianceBin |  |
| 483880621 | Strawberry Syrup (Source - Strawberry Syrup) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 494894462 | Bay Leaves (Plant - Bay Leaves - Reroll Per Day) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 505496455 | Heated Mixer (Mixer - Heated) | Keep |  | upgrade | Medium | 60 | Automation | Uncommon | Null | Normal |  | CItemHolder CNoBadProcesses | Chop Knead Cook |
| 509800268 | Dish Source Cabinet (Dish Selection Cabinet) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CTriggerPlayerSpecificUI CDishSourceCabinet |  |
| 524986663 | Buffet - Heated (Buffet Counter - Heated) | Remove | front of house (customers never come inside) | no | Expensive | 120 | FrontOfHouse | Uncommon | Null | Normal |  | CProvidesBuffet CItemHolder CApplianceRequiresPathable CNoBadProcesses | Cook |
| 531866927 | Vase (Formal Vase) | Remove | decor | yes | DecoCheap | 30 | Decoration | Uncommon | Formal | Normal |  | CGivesDecoration |  |
| 532701855 |  (Tree) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 532998682 | Dumbwaiter (Dumbwaiter) | Keep |  | yes | Medium | 60 | Automation | Uncommon | Null | Normal |  | CApplianceDumbWaiter CItemHolder CRequiresActivation CIsInactive CItemTransferRestrictions |  |
| 540526865 | Enchanted Plates (Self-Cleaning Plate Stack) | Remove | washing up (clean process) | no | Medium | 60 | None | Common | Null | Normal |  | CItemProvider CItemHolder CItemHolderPreventTransfer CItemHolderOnlySpecificItem CItemHolderPreventMergeIntoHeld | Clean |
| 555321421 | Rabbit Poster (Bunny Poster) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  | CMustHaveWall CFixedRotation |  |
| 564388954 |  (Food Source) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemHolderFilter |  |
| 585649337 |  (Witch Hut Wall Panel) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 591400026 | Rug (Cosy Rug) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Common | Charming | Normal |  | CGivesDecoration CHighlyFlammable |  |
| 595306349 | Seaweed (Source - Seaweed) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 602693523 | Sundae Glasses (Source - Sundae Glasses) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 620400448 | Affordable Bin (Affordable Bin) | Remove | decor | yes | DecoCheap | 30 | Decoration | Common | Affordable | Normal |  | CApplianceBin CGivesDecoration |  |
| 624465484 | Scrubbing Brush (Scrubbing Brush Provider) | Keep |  | yes | Cheap | 20 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| 638034870 | Service Counter (x Service Counter) | Remove | table or chair | no | Medium | 60 | FrontOfHouse | Common | Null | Normal | CTableModifier (TableSet) | CApplianceTable CItemProvider CDynamicItemProvider CItemHolder CNoTableConsumables |  |
| 639111696 | Breadsticks (Breadstick Box) | Remove | provides Breadsticks, placed at a table | yes | Cheap | 20 | FrontOfHouse | Common | Null | Normal |  | CItemProvider |  |
| 642318074 | Classical Globe (Fancy Globe) | Remove | decor | yes | DecoMedium | 60 | Decoration | Rare | Exclusive | Normal |  | CGivesDecoration |  |
| 645876063 |  (Setting Selector) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CSettingSelector |  |
| 668664567 | Calm Painting (Painting) | Remove | decor | yes | DecoMedium | 60 | Decoration | Uncommon | Null | Normal | CTableModifier (Room) | CMustHaveWall |  |
| 684514756 |  (Tree Set - Bottom Left Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 689268680 | Ghostly Rolling Pin (Ghost Rolling Pin) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CAutomatedInteractor CAutomatedInteractorProcessRestriction CAutomatedInteractorRandomActiveInterval |  |
| 708507454 |  (Tree - Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 723626409 | Trainers (Shoe Rack - Trainers) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CShoeSelector |  |
| 735786885 | Cranberry (Source - Cranberry) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 739504637 | Auto Plater (Auto Plater) | Reskin | servingware provider (to-go box dispenser) | upgrade | Cheap | 20 | Misc | Uncommon | Null | Normal |  | CItemHolder CAutomatedInteractor CItemHolderFilter CItemProvider |  |
| 744277037 | Abstract Lamp (Formal Standing Lamp) | Remove | decor | yes | DecoCheap | 30 | Decoration | Uncommon | Formal | Normal |  | CGivesDecoration |  |
| 744482650 | Magic Mirror (Magic Mirror) | Keep |  | no | Medium | 60 | Automation | Common | Null | Normal |  | CMustHaveWall CFixedRotation CAutoPartner CPartnerInteractionProxy |  |
| 745886540 | Taco Trays (Provider - Taco Tray) | Keep |  | yes | Medium | 60 | Cooking | Common | Null | Normal |  | CItemProvider |  |
| 756364626 | Plant (Plant) | Remove | decor | yes | DecoMedium | 60 | Decoration | Uncommon | Null | Normal | CTableModifier (Tiles 2) |  |  |
| 759552160 | Burger Buns (Source - Burger Buns) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 766611805 | Fume Hood (tic.automationphase2 - FumeHood) [mod tic.automationphase2] | Keep |  | yes | Medium | 40 | Technology | Uncommon | Null | Normal |  | CFumeHood |  |
| 782648278 | Cauldron (Cauldron) | Keep |  | no | Medium | 60 | Cooking | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CNoBadProcesses CCausesSpills | Cook |
| 783588616 | Chocolate (Source - Chocolate) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CItemProvider |  |
| 785615801 | Neon Sign (Love Sign) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  | CMustHaveWall CFixedRotation |  |
| 801015432 | Ice Dispenser (Ice Dispenser) | Keep |  | yes | Cheap | 20 | Cooking | Common | Null | Normal |  | CItemHolder CItemProvider CFillAtInterval |  |
| 805530854 |  (Tutorial Hob) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CItemHolder CNoBadProcesses | Cook |
| 825737084 | Chocolate Syrup (Source - Chocolate Syrup) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 834743908 |  (Interaction Proxy) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| 862493270 | Hob (Hob) | Keep |  | yes | Cheap | 20 | Basic, Cooking | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CCausesSpills | Cook |
| 871235082 |  (Animal Bowl) | Remove | table or chair | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceTable CItemHolder CItemStorage |  |
| 892856538 |  (Fryer) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CRequiresActivation CItemHolder | Cook |
| 898862607 | Wall Candle (Wall Candle Decoration) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  | CMustHaveWall |  |
| 908498444 | Ceiling Light (Formal Roof Light) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Uncommon | Formal | Normal |  | CGivesDecoration |  |
| 923307040 |  (Force Witch Decor - Unassigned Floor) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CApplyInitialDecor |  |
| 925796718 | Flour (Source - Flour) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 933445633 |  (Countryside Ground) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 938247786 | Chair (Chair) | Remove | table or chair | no | Free | 0 | None | Common | Null | Normal |  | CApplianceChair CImmovable CFixedRotation CAllowMobilePathing |  |
| 944301512 |  (Double Oven) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemStorage CFixedRotation | Cook |
| 946079892 |  (Practice Mode Trigger) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CTriggerPracticeMode CImmovable CFixedRotation CDestroyApplianceAtDay CRequiresGenericInputIndicator |  |
| 949631021 |  (Accounting Desk) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 951367272 |  (Unoccupied Room Indicator) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation |  |
| 961148621 | Eggs (Source - Egg) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider | Chop Knead |
| 965503721 |  (Turbo Street Piece) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CFixedRotation |  |
| 973562672 |  (Greenhouse Nursery) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter CSeedlingNursery |  |
| 976574457 | Corn (Source - Corn) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1010867759 |  (Workshop Garage Room Locked) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| 1063254979 |  (Blueprint) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CPurchaseAfterDuration CDisplayDuration CTakesDuration |  |
| 1071144288 | Chili (Plant - Chili - Add Heat) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 1076426452 |  (Greenhouse Room Locked) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| 1083874952 | Sink (Sink - Normal) | Keep | plain sink (kept for pans and pots) | yes | Cheap | 20 | Basic, Plumbing | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CItemProvider CCausesSpills CApplianceSinkBin | Clean |
| 1127950131 |  (Greenhouse Sun Effects) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CAllowPlacingOver CStatic |  |
| 1129858275 | Tray Stand (Tray Stand) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |
| 1134699240 |  (Tree - Lake) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1139247360 | Research Desk (Blueprint Upgrade Desk) | Remove | research or blueprint desk | yes | MediumCheap | 40 | Office, BlueprintUpgrader | Common | Null | Normal | CCabinetModifier (Tiles 1) | CCountsAsBlueprintImprover CDeskTarget CTakesDuration CDisplayDuration CDurationRequiresDeskTarget CModifyBlueprintStoreAfterDuration |  |
| 1147639502 | Balloons (Balloons) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal |  |  |  |
| 1150470926 | Instant Wand (Instant Wand Stand) | Keep |  | no | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| 1154757341 | Starter Hob (Hob - Starting) | Keep |  | no | VeryCheap | 5 | Cooking | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CCausesSpills | Cook |
| 1154874054 |  (Greenhouse Switch) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 1159228054 | Bin (Infinite Bin) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceBin |  |
| 1171429989 |  (Reroll Shop Trigger) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CFixedRotation CDestroyApplianceAtDay CRerollShopAfterDuration CTakesDuration CDisplayDuration CRequiresGenericInputIndicator |  |
| 1178498897 |  (Tree Set - Bottom Right Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1193867305 | Lettuce (Source - Lettuce) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1199575543 |  (Workshop Fence) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 1220439284 | Indoor fountain (Fountain) | Remove | decor | yes | DecoMedium | 60 | Decoration | Uncommon | Formal | Normal |  | CGivesDecoration |  |
| 1233091186 | Chandelier (Fancy Chandelier) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Common | Exclusive | Normal |  | CGivesDecoration |  |
| 1266458729 | Safety Hob (Hob - Safe) | Keep |  | upgrade | Medium | 60 | Cooking | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CNoBadProcesses CCausesSpills | Cook |
| 1270423542 |  (Item Source Reservation) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceIngredientSlot |  |
| 1274763392 |  (Map) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 1286554202 | Fire Extinguisher (Fire Extinguisher Holder) | Keep |  | yes | Cheap | 20 | Misc | Common | Null | Normal |  | CItemProvider |  |
| 1313278365 | Ghostly Knife (Ghost Knife) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CAutomatedInteractor CAutomatedInteractorProcessRestriction CAutomatedInteractorRandomActiveInterval |  |
| 1313469794 | Plates (Plate Stack) | Reskin | servingware provider (to-go box dispenser) | yes | Cheap | 20 | Misc | Common | Null | Normal |  | CItemProvider |  |
| 1314289638 |  (Greenhouse Pruning Station) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter CTakesDuration CDisplayDuration CPruneSeedAfterDuration CHideApplianceIndicator |  |
| 1329097317 | Mixer (Mixer) | Keep |  | yes | Medium | 60 | Automation | Common | Null | Normal |  | CItemHolder | Chop Knead |
| 1351951642 | Floor Buffer (Floor Buffer Station) | Keep |  | yes | Expensive | 120 | Misc | Rare | Null | Normal |  | CItemProvider |  |
| 1358522063 | Candle Box (Candle Box) | Remove | provides Candle, placed at a table | yes | Medium | 60 | FrontOfHouse | Common | Null | Normal |  | CItemProvider |  |
| 1363960331 |  (Map Pedestal - Seeded) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CItemHolderFilter |  |
| 1365126444 |  (Halloween Wall) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1365340297 | Kneading Counter (Kneading Station X) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder | Knead Chop |
| 1377093570 | Tea cups (Source - Tea Cups) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1391464545 |  (Force Witch Decor - Kitchen Floor) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CApplyInitialDecor |  |
| 1419995156 |  (Mess - Kitchen 2) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CDisplayDuration CStackableMess CMessDetails |  |
| 1421565118 | Ghost Bunting (Ghost Bunting Decoration) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  | CMustHaveWall |  |
| 1425494045 |  (Reload Crash) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CTriggerFullSaveLoad CRequiresGenericInputIndicator |  |
| 1436010410 |  (Rune Rock 1) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1446975727 | Blueprint Desk (Blueprint Ordering Desk) | Remove | research or blueprint desk | upgrade | Medium | 60 | Office | Rare | Null | Normal |  | CApplianceDeskIterate CGrantsExtraBlueprint CRemovesShopBlueprint |  |
| 1467371088 | Power Sink (Sink - Power) | Remove | washing up (clean process) | upgrade | Medium | 60 | Plumbing | Uncommon | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CCausesSpills CApplianceSinkBin | Clean |
| 1470180731 | Lemon Tree (Source - Lemon) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 1485375733 |  (Seeded Run Source) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemHolderFilter |  |
| 1492264331 | Vanishing Circle (Vanishing Circle) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CDestroyHolderAfterDuration CTakesDuration CDisplayDuration CDurationRequiresHeldItem |  |
| 1521405905 | Shoddy Counter (Counter - Weak Starting) | Keep |  | no | Cheap | 20 | Basic | Common | Null | Normal |  | CItemHolder | Chop Knead Steep Tea |
| 1528688658 | Napkins (Napkin Box) | Remove | provides Napkin, placed at a table | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| 1551024733 | Brand Mascot (Formal Dog Statue) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Uncommon | Formal | Normal |  | CGivesDecoration |  |
| 1551609169 | Bin (Bin) | Keep |  | yes | Cheap | 20 | Misc | Common | Null | Normal | CTableModifier (Tiles 2) | CApplianceBin |  |
| 1553046198 |  (Blueprint Letter) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CFixedRotation CImmovable |  |
| 1569358344 | Barrel (Cosy Barrel) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Common | Charming | Normal |  | CItemHolder CGivesDecoration |  |
| 1586911545 | Discount Desk (Blueprint Discount Desk) | Remove | research or blueprint desk | upgrade | Expensive | 120 | Office | Rare | Null | Normal | CCabinetModifier (Tiles 1) | CDeskTarget CTakesDuration CDisplayDuration CDurationRequiresDeskTarget CModifyBlueprintStoreAfterDuration |  |
| 1595436560 |  (Sleigh - Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1621490890 |  (Small Shed) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1630557157 |  (Buffed Floor) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CSlowPlayer CTakesDuration CDestroyAfterDuration CDestroyApplianceAtNight CFireImmune CSnapToTile |  |
| 1631244582 | Sage (Plant - Sage - Three Rerolls) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 1636658728 |  (x Bedroom Costume Selector) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CCosmeticSelector |  |
| 1648733244 | Coffee Table (Coffee Table) | Remove | table or chair | yes | MediumCheap | 40 | FrontOfHouse | Uncommon | Null | Normal |  | CApplianceTable CItemHolder CItemStorage CNoAttachedBonuses |  |
| 1653145961 | Dish Rack (Dirty Plate Stack DEBUG) | Remove | provides dirty Plate - Dirty (washing up) | no | Cheap | 20 | None | Common | Null | Normal |  | CItemProvider |  |
| 1656358740 | Prep Station (Prep Station) | Keep |  | yes | Cheap | 20 | Misc | Common | Null | Normal |  | CItemProvider CDynamicItemProvider |  |
| 1659152562 |  (Office Desk) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemHolderFilter |  |
| 1668340088 |  (Run Board Decoration) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 1710403103 |  (Greenhouse Shelf) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter |  |
| 1710403104 |  (Greenhouse Shelf End) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter |  |
| 1724963734 | Neon Sign (Affordable Neon Sign 1) | Remove | decor | yes | MediumCheap | 40 | Decoration | Uncommon | Affordable | Normal |  | CMustHaveWall CGivesDecoration |  |
| 1732122842 |  (Flooring Applicator) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 1738351766 | Rolling Pin (Rolling Pin Provider) | Keep |  | yes | Cheap | 20 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| 1752654754 |  (Rock) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1765889988 | Kitchen Floor Protector (Floor Protector) | Keep |  | yes | Cheap | 20 | FrontOfHouse, Misc | Common | Null | Normal |  |  |  |
| 1771016910 |  (Card Viewer) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CItemHolder CImmovable |  |
| 1776760557 | Lasting Mop (Mop Bucket - Lasting) | Keep |  | upgrade | Medium | 60 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| 1796077718 | Wellies (Shoe Rack - Wellies) | Keep |  | yes | Medium | 60 | Misc | Uncommon | Null | Normal |  | CShoeSelector |  |
| 1797739089 | Christmas Tree (x old Christmas Tree) | Remove | decor | no | Free | 0 | SpecialEvent | Common | Null | Normal | CTableModifier (Tiles 3) |  |  |
| 1799769627 | Hot Dogs (Source - Hotdog) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1800865634 | Thin cut meat (Source - Thin Meat) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1807525572 | Beans (Source - Beans) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1823459359 |  (Map Source) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemHolderFilter |  |
| 1830133512 | Gumball Machine (Affordable Gumball Machine) | Remove | decor | yes | DecoCheap | 30 | Decoration | Common | Affordable | Normal |  | CGivesDecoration |  |
| 1834063794 | Nuts (Source - Nuts) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1836107598 | Safety Hob (Shed - Teleport Target) | Keep |  | no | Medium | 60 | Cooking | Common | Null | Normal |  | CItemHolder CImmovable CFixedRotation CConveyPushItems CHideHeldProgressIndicator |  |
| 1855052205 |  (Halloween Bridge) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1860904347 | Soaking Sink (Sink - Soak) | Remove | washing up (clean process) | upgrade | Cheap | 20 | Plumbing | Common | Null | Normal | CTableModifier (Tiles 2) | CItemHolder CApplianceSinkBin | Clean |
| 1861256409 |  (Greenhouse Watering Station) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CFixedRotation CItemHolder CItemHolderFilter CTakesDuration CDisplayDuration CWaterSeedAfterDuration CHideApplianceIndicator |  |
| 1872560572 | Strawberries (Source - Strawberry) | Keep |  | yes | Medium | 60 | Cooking, Misc | Common | Null | Normal |  | CItemProvider |  |
| 1890408483 |  (Storage Cupboard) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CItemHolder CItemStorage |  |
| 1895329114 |  (Christmas Office Decoration) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  |  |  |
| 1911132834 |  (Halloween Trees) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1921027834 | Gas Limiter (Gas Limiter) | Keep |  | yes | Medium | 60 | Cooking | Uncommon | Null | Normal | CApplianceSpeedModifier (Directional) |  |  |
| 1973114260 | Conveyor (Belt) | Keep |  | yes | Cheap | 20 | Automation | Common | Null | Normal |  | CItemHolder CConveyPushItems CConveyCooldown CApplianceGrabPoint |  |
| 1974518256 | Wall-Mounted Broom (Witch Broom Decoration) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  | CMustHaveWall |  |
| 1980900762 |  (Flowerbed) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 1982723607 | Pumpkin Bunting (Pumpkin Bunting Decoration) | Remove | decor | yes | Free | 0 | SpecialEvent | Common | Null | Halloween |  | CMustHaveWall |  |
| 2000892639 | Table - Stone (Table - Permanent Consumables) | Remove | table or chair | no | Medium | 60 | FrontOfHouse | Rare | Null | Normal |  | CApplianceTable CItemHolder CItemStorage CHolderFirstIfStorage CPreserveTableConsumables |  |
| 2023704259 | Sharp Knife (Sharp Knife Provider) | Keep |  | yes | Cheap | 20 | Misc | Uncommon | Null | Normal |  | CItemProvider |  |
| 2029957333 |  (Small Shed - Christmas) | Keep |  | no | Medium | 60 | None | Common | Null | Normal |  | CImmovable CStatic |  |
| 2031496644 |  (Force Witch Decor - Dining Wall) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CImmovable CStatic CApplyInitialDecor |  |
| 2041631136 |  (Wallpaper Applicator) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 2044081363 | Levitation Line (Levitation Belt) | Keep |  | no | Cheap | 20 | Automation | Common | Null | Normal |  | CItemHolder CConveyPushItems CConveyCooldown CApplianceGrabPoint |  |
| 2073091578 |  (Wheelie Bin) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CApplianceExternalBin CImmovable CApplianceBin CFixedRotation |  |
| 2076966627 | Rug (Fancy Rug) | Remove | decor | yes | DecoMediumCheap | 40 | Decoration | Uncommon | Exclusive | Normal |  | CGivesDecoration CHighlyFlammable |  |
| 2080633647 | Sharp Cutlery (Sharp Cutlery) | Remove | provides Sharp Cutlery, placed at a table | yes | Medium | 60 | FrontOfHouse | Uncommon | Null | Normal |  | CItemProvider |  |
| 2095304286 |  (Witch Ground with River) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  |  |  |
| 2114150010 |  (Upgrade Progress View) | Keep |  | no | Cheap | 20 | None | Common | Null | Normal |  | CUpgradesTracker |  |
| 2127051779 | Compactor Bin (Bin - Compactor) | Keep |  | upgrade | Cheap | 20 | Misc | Common | Null | Normal | CTableModifier (Tiles 2) | CApplianceBin |  |
| 2136474391 | Doughnut Tray (Source - Doughnut  Tray) | Keep |  | yes | Expensive | 120 | Misc | Uncommon | Null | Normal |  | CItemProvider CItemHolder | Chop Knead |

## Customer types

| ID | Name | Detail |
| --- | --- | --- |
| -1977969432 | First Date | generic False, group 2..2 |
| -1011723507 | Couple | generic False, group 2..2 |
| -260015680 | Generic Customer | generic True, group 0..0 |
| 294644687 | Double Dates | generic False, group 4..4 |

## Decor

| ID | Name | Detail |
| --- | --- | --- |
| -2142082440 | Wallpaper - Pattern - Bones | Wallpaper, available True, applicator Wallpaper Applicator |
| -2027669857 | Floor - Carpet - Odd Beige | Floor, available True, applicator Flooring Applicator |
| -1951323820 | Wallpaper - CNY 3 | Wallpaper, available True, applicator Wallpaper Applicator |
| -1941228876 | Floor - Wood - Neat Planks | Floor, available True, applicator Flooring Applicator |
| -1912408828 | Wallpaper - Basic - Green | Wallpaper, available True, applicator Wallpaper Applicator |
| -1869605173 | Wallpaper - Stripes - Green | Wallpaper, available True, applicator Wallpaper Applicator |
| -1765627192 | Wallpaper - Stripes - Orange | Wallpaper, available True, applicator Wallpaper Applicator |
| -1630328484 | Floor - Tiles - Black and White | Floor, available True, applicator Flooring Applicator |
| -1581156166 | Floor - Tiles - Slate | Floor, available True, applicator Flooring Applicator |
| -909214682 | Wallpaper - Basic - Blue | Wallpaper, available True, applicator Wallpaper Applicator |
| -447054917 | Floor - Lino - Blue | Floor, available True, applicator Flooring Applicator |
| -281022317 | Floor - Planks - Tattered | Floor, available True, applicator Flooring Applicator |
| -247477402 | Wallpaper - Basic - Yellow | Wallpaper, available True, applicator Wallpaper Applicator |
| -128404883 | Floor - Tiles - Hex | Floor, available True, applicator Flooring Applicator |
| -98508441 | Wallpaper - Hearts | Wallpaper, available True, applicator Wallpaper Applicator |
| 12309799 | Wallpaper - Stripes - Blue | Wallpaper, available True, applicator Wallpaper Applicator |
| 32074585 | Wallpaper - Basic - Deep Red | Wallpaper, available True, applicator Wallpaper Applicator |
| 39375073 | Floor - Carpet - Red | Floor, available True, applicator Flooring Applicator |
| 182226086 | Wallpaper - CNY 2 | Wallpaper, available True, applicator Wallpaper Applicator |
| 262448704 | Floor - Wood - Chevrons | Floor, available True, applicator Flooring Applicator |
| 264635314 | Floor - Carpet - Blue | Floor, available True, applicator Flooring Applicator |
| 283381985 | Wallpaper - Pattern - Floral | Wallpaper, available True, applicator Wallpaper Applicator |
| 392388777 | Floor - Tiles - Cobblestone | Floor, available True, applicator Flooring Applicator |
| 403272335 | Wallpaper - CNY 1 | Wallpaper, available True, applicator Wallpaper Applicator |
| 692869852 | Wallpaper - Basic - Beige | Wallpaper, available True, applicator Wallpaper Applicator |
| 770049390 | Wallpaper - Tiles - Red | Wallpaper, available True, applicator Wallpaper Applicator |
| 770196872 | Wallpaper - Hearts Icons | Wallpaper, available True, applicator Wallpaper Applicator |
| 824277831 | Wallpaper - Trees | Wallpaper, available True, applicator Wallpaper Applicator |
| 1039076012 | Wallpaper - Pattern - Snow | Wallpaper, available True, applicator Wallpaper Applicator |
| 1239121153 | Floor - Marble Dark | Floor, available True, applicator Flooring Applicator |
| 1319696126 | Wallpaper - Tiles - Blue | Wallpaper, available True, applicator Wallpaper Applicator |
| 1327221289 | Wallpaper - Stripes - Red | Wallpaper, available True, applicator Wallpaper Applicator |
| 1519770899 | Floor - Planks - Smart | Floor, available True, applicator Flooring Applicator |
| 1542896199 | Floor - Marble | Floor, available True, applicator Flooring Applicator |
| 1721147734 | Floor - Tiles - Terracotta | Floor, available True, applicator Flooring Applicator |
| 1802235039 | Wallpaper - Leaves | Wallpaper, available True, applicator Wallpaper Applicator |
| 1957884903 | Floor - Tiles - Simple | Floor, available True, applicator Flooring Applicator |
| 2048792633 | Wallpaper - Basic - Red | Wallpaper, available True, applicator Wallpaper Applicator |
| 2057848768 | Wallpaper - Turkey | Wallpaper, available False, applicator Wallpaper Applicator |
