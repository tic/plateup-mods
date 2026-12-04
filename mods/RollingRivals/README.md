# Rolling Rivals

**PlateUp! goes head to head.** Two to four food trucks park around the same court, each crewed by its own team, and they all fight over the same hungry crowd. Serve fast, keep your line happy, and be the last truck still rolling.

![Four food trucks competing for customers around a shared court](docs/images/four-trucks.png)

> **Status:** in development. A whole match runs start to finish in testing, but it isn't ready for general play yet.

## Pick your truck in the HQ parking lot

Roll up the big shutter in the HQ's loading bay and you'll find a fenced parking lot with four parked food trucks: red, blue, yellow and green. This is the lobby.

![The HQ parking lot lobby with four colourful food trucks and a recipe table](docs/images/lobby.png)

- **Choose a dish** by carrying a recipe card from the recipe table to your truck's pedestal.
- **Paint your truck** at its paint station and cycle through 20 team colours.
- **Stand in your truck's zone** with your teammate (up to two per truck). When everyone is in a zone, the match starts.
- The host sets the match length and the setup timer from the mod's settings, and a sign in the lot shows them.

## Every truck has its own identity

Each truck gets a name that's a pun on its dish (*Lettuce Roll*, *Kale on Wheels*, *Steak Out*, *Crust Rider*…) on a big restaurant sign, painted in your team colour from the trim to the wheels. Don't like the name? Rename it during setup. During a match, plates become cardboard to-go trays and plate stacks become box dispensers.

![Two trucks, Lettuce Roll and Green Machine, mid-match with the reputation HUD on top](docs/images/two-trucks.png)

## Serve through the window

- Each truck has a **serving hatch**: a shelf outside the window. Customers walk up, order your dish, and leave as soon as the food lands on the shelf.
- Customers walk in from the street and pick a truck. **Shorter lines draw more customers.** Lines form in front of each window and snake back across the court.
- Two patience bars keep the pressure on: the **window bar** for the customer being served, and the **line bar** for everyone still waiting.
- Lost a customer? There's a chance they'll walk over and join a rival's line instead.
- **Poach their customers.** Stand near a line holding a finished main in a to-go box and its customers may switch to the back of the line of the truck that serves that dish. Hold your own dish to win them for yourself, or a third truck's dish to send a rival's customers somewhere else. The more fed up they are with waiting, the likelier they are to come over. Each customer can only be talked round once, and the one at the window won't budge.
- Customers wear the colour of the truck they picked first, so you can see at a glance whose line is whose, and who defected.
- **Fancy orders pay more.** Build what a variant of your dish needs (a cheese source for cheeseburgers, say) inside your truck or on its apron before the day starts, and some of that day's customers order the variant and pay half as much again. Don't want them? Take the appliance away before the next day.

## Reputation is your health bar

- **+1** for every customer served.
- **−10** for every customer whose patience runs out (−5 if they had already come over from another truck).
- Hit **0** and your truck is eliminated: it goes dark, and your crew spectates the rest of the match.
- Harder recipes give customers more patience, so a three-star dish isn't a death sentence.
- Every change floats up over your truck as a green or red number, seen only by your team.

## Build up your truck between days

- Each day starts with a **timed setup**. Press ready, just like in a normal restaurant, to skip ahead once everyone is set.
- Every truck has **its own money**, and customers pay well, so you can afford to automate in a short match.
- Each night after a day your truck gets **five blueprint letters** of its own (none in the first setup: nobody has money yet), with plenty of upgraded appliances among them. Only your crew can open, carry or buy them. The reroll sign on the corner of your apron gets just one coin dearer each time you use it.
- Every truck starts with a working kit for its dish (a to-go dispenser, counter, hob, bin, and whatever the dish needs) plus a **Blueprint Cabinet** and a **Research Desk**.
- Food goes out in to-go boxes, and an empty box can go back into its dispenser. There are no plates to wash, so there are no plate blueprints either.
- Full bin bags go in the **shared dumpster** at the top of the court. Anyone can walk there.
- **Hands off other trucks.** During setup you can't touch anything belonging to another truck. During service only a truck's own crew can get through its back door, but its apron is fair game: rivals can use the appliances out there (they just can't turn its grabbers). Food left on a rival's serving shelf is there for the taking.
- Each night a summary shows how every truck did that day.

![The night summary listing each truck's served, lost and earned](docs/images/night-summary.png)

## A new card every day

From day 2, every setup starts with a **card** drawn for all trucks alike, and every card stays in play until the match ends. Early cards are mild and can come up again to stack (Rush Hour, Big Tippers, Short Fuse, Inflation...); later ones only make things harder (Faulty Wiring, Food Critics, Lunch Rush...), and the final day brings a hard or extreme one, such as Catering Job, Skeleton Crew or Nothing Under the Sun. Each new card is shown like a vanilla card as setup begins and stays on screen until everyone presses ready (that ready only dismisses the card; ready up again to start the day), and every card in play is in the pause menu's card list.

## Last truck standing, or sudden death

The match ends when only one truck is left, or after the final day, when the highest reputation wins. A tie for the top goes to **sudden death**: the final day ends with an ordinary night (summary, shop, building), and the next day is sudden death: reputation is frozen, customers arrive faster and faster (one every second per truck after ten minutes) while patience drains away, and the first truck to lose a customer is out, with 0 reputation on the results. Its whole line walks over to the trucks still standing.

![The match results screen: Green Machine wins](docs/images/results.png)

Then everyone heads back to the HQ. Matches are never saved, so your normal runs are untouched.

## Fair play for uneven teams

A solo chef against a duo isn't hopeless: a short-handed truck draws fewer customers and earns more per serve. If a team's whole crew disconnects, the truck waits 30 seconds for them to come back before it's eliminated, and players who rejoin go straight back to their truck.

**Leaving on purpose.** A client can pick **Abandon** in the pause menu (with a confirm) to drop out of the match and go back to their own game. If everyone on a truck abandons, it's eliminated straight away, with no 30-second wait, and a player who abandoned and rejoins only watches. When the host picks Abandon, the match ends for everyone with no winner.

## Works well with

- [Automation: Phase 2](../AutomationPhase2/): practice mode is off during a match, so AP2's hold-to-edit grabbers are the way to set up smart and rotating grabbers.
- [Chef View](../ChefView/): run your truck in first person.

## Requirements

[KitchenLib](https://steamcommunity.com/sharedfiles/filedetails/?id=2898069883) and [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2898033283) from the Steam Workshop.

Building, testing, settings and design notes: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md), [docs/ROADMAP.md](docs/ROADMAP.md).
