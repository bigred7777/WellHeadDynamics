# First run on your machine

This gets WellStrap running against the SQL Server on your development machine,
with one tenant of each tier. It takes about fifteen minutes.

## What you need

- .NET SDK 11
- Node.js 22 or later (it includes npm)
- SQL Server on `localhost` (the default instance), with a Windows login that
  may create databases

## 1. Check the connection string

Both of these files hold the central database's connection string. They must
be the same:

- `src/WellheadDynamics.WellStrap.DbMigrator/appsettings.json`
- `src/WellheadDynamics.WellStrap.HttpApi.Host/appsettings.json`

They are set to:

```
Server=localhost;Database=WellStrap;Trusted_Connection=True;TrustServerCertificate=True
```

To use a named instance, change `localhost` to, for example,
`localhost\SQL2022` in both files.

## 2. Create the central database

From the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
```

Expected: the output ends with `OK   Host`, and SQL Server now has a database
named `WellStrap`.

## 3. Build the web app

```powershell
cd react
npm install
npm run build
cd ..
```

Expected: `src/WellheadDynamics.WellStrap.HttpApi.Host/wwwroot/app` contains
`index.html` and an `assets` folder.

While you are changing the React app, run `npm run dev` in the `react` folder
instead. It rebuilds into the same folder on every change. There is no separate
front-end address: you always browse the site itself.

## 4. Start the site

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

From Visual Studio, choose the run profile
**WellheadDynamics.WellStrap.HttpApi.Host**. Do not run it under IIS Express:
IIS Express answers only to the name `localhost`, so every tenant address
(`shared1.dev.localhost` and so on) fails with "Bad Request - Invalid
Hostname". The project no longer offers an IIS Express profile for that reason.

Browse to <https://localhost:44355>. You are redirected to `/app/` and then to
the WellStrap sign-in page, which says "Host administration".

Sign in as the host administrator the template seeds:

- User name: `admin`
- Password: `1q2w3E*`

Change this password before anyone else can reach the site.

## 5. Create one tenant of each tier

In **Tenants**, choose **New tenant**:

| Name | Tier | Connection string |
|---|---|---|
| `shared1` | Shared | (none) |
| `ded1` | Dedicated | `Server=localhost;Database=WellStrap_ded1;Trusted_Connection=True;TrustServerCertificate=True` |

Give each an administrator email and password. For `ded1`, use **Test
connection** first; it should say "Connection succeeded." even though the
database does not exist yet, because WellStrap creates it.

Expected:

- Both tenants are listed, `shared1` as Shared and `ded1` as Dedicated.
- SQL Server has a new database `WellStrap_ded1`, and
  `SELECT COUNT(*) FROM WellStrap_ded1.dbo.AbpUsers` returns 1.
- `SELECT Value FROM WellStrap.dbo.AbpTenantConnectionStrings` shows a value
  that starts with `enc:`. The connection string is stored encrypted.

## 6. Sign in to each tenant

Each tenant has its own address:

- <https://shared1.dev.localhost:44355>
- <https://ded1.dev.localhost:44355>

Sign in with the administrator you gave each tenant: user name `admin` (or
the administrator email) and the password you entered for it. The host's own
`admin` account does not exist inside a tenant. The sign-in page shows
the tenant's name. Create a user and a role in each.

Expected:

- Each tenant sees only its own users and roles.
- <https://nobody.dev.localhost:44355> shows "Tenant not found".

If the browser warns about the certificate on these addresses, the development
certificate on your machine predates .NET 10, which added `*.dev.localhost` to
it. Replace it:

```powershell
dotnet dev-certs https --clean
dotnet dev-certs https --trust
```

## 7. Deactivate a tenant

Sign in on the host side again (<https://localhost:44355>), and in **Tenants**
deactivate `shared1`. Reload the `shared1` tab.

Expected: "This tenant is deactivated". Activate it again and it works.

## 8. Run the upgrade command again

Stop the site, then:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
```

Expected: `OK   Host` and `OK   ded1`. See `database-upgrade.md` for what the
output means.

## 9. Wells and demo data (stage 1B)

If you ran steps 1 to 8 before the wells stage was added, bring everything up
to date first. Stop the site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds the wells tables to the central database and to every
dedicated tenant's database, gives each tenant its starting lists (statuses,
classes, lift types), and grants each tenant's `admin` role the new
permissions. Expected: `OK   Host` and `OK   ded1`.

Then, signed in to `https://shared1.dev.localhost:44355` as that tenant's
administrator:

1. The top of the page shows **Wells** and **Setup**.
2. Open **Setup**, then **Lists**. Expected: five statuses, starting with
   Active.
3. Open **Setup**, then **Demo data**, and choose **Load demo data**. It
   creates 300 wells and can take up to a minute.
4. Choose **Open the well list**. Expected: "Showing 1 to 25 of 300".
5. Type `mesa` in the search box. Expected: 20 wells on the lease
   "Mesa Verde Unit".
6. Open **Mesa Verde Unit # 2H**. Expected: two wellbores, "Original hole" and
   "Sidetrack 1", and a completion under each.
7. On "Mesa Verde Unit # 3", choose **Record a change**, pick a different
   status, and save. Expected: a new first row in its history dated today.
8. Go back to **Setup**, then **Demo data**. Expected: no button, and a note
   that the tenant already has 300 wells.

Repeat steps 3 to 6 on `https://ded1.dev.localhost:44355`. Its wells are
stored in its own database: in SQL Server Management Studio,
`SELECT COUNT(*) FROM WsWells` returns 300 in `WellStrap_ded1` and does not
change in `WellStrap` when you load into `ded1`.

## 10. Well detail (stage 2A)

This stage adds what is in the hole: casing, liners, tubing and rods with
their components, hole sections, cement, perforations, plugs, formation tops
and fluid levels. Stop the site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds the well detail tables to the central database and
to every dedicated tenant's database, and gives each tenant its starting
lists (string types, component types, plug types, cement-top methods).
Expected: `OK   Host` and `OK   ded1`.

Then, signed in to `https://shared1.dev.localhost:44355` as that tenant's
administrator:

1. Open **Setup**, then **Lists**. Expected: the list of lists now ends with
   Formations, String types, Component types, Plug types and Cement top
   methods. Choose **Component types**. Expected: a **Kind** filter, and
   "Casing" marked as main pipe.
2. Open **Setup**, then **Demo data**.
   - If you loaded demo data in step 9, the page offers **Add demo well
     detail**. Choose it. It can take up to a minute and touches only the
     demo wells.
   - If the tenant has no wells yet, choose **Load demo data** instead. It now
     loads the wells and their detail together and can take a minute or two.
3. Choose the link the page shows when it finishes, or open
   **Mesa Verde Unit # 9** from the well list and choose the **Strings** tab.
   Expected: three strings under "Wellbore 1": surface casing, production
   casing, and a production liner whose depths start several thousand feet
   down, not at 0. The liner's first component is a liner hanger, and each
   component shows a top and a bottom depth.
4. Open **Mesa Verde Unit # 11**, **Strings** tab, and tick **Show pulled
   strings**. Expected: four tubing strings, three of them marked "Pulled".
5. Open **Mesa Verde Unit # 15**. Expected: a yellow box at the top saying
   there is 1 thing to check (casing deeper than the total depth), and a
   count of 1 on the **Strings** tab. Wells 13, 16, 17 and 18 each show one
   warning of a different kind; the other wells on that lease show none.
6. Open **Mesa Verde Unit # 12**, **Perforations** tab. Expected: one row
   under "Open" and one under "Closed". On the **Plugs and junk** tab: a
   cement retainer.
7. On any well's **Strings** tab, choose **Pull string** on its tubing, give
   today's date, and save. Then choose **Run a string**, pick "Tubing", and in
   **Copy components from** pick the string you just pulled. Expected: a new
   tubing string with the same components, and the old one hidden until
   "Show pulled strings" is ticked.
8. Go back to **Setup**, then **Demo data**. Expected: no button.

Repeat steps 2 and 3 on `https://ded1.dev.localhost:44355`. In SQL Server
Management Studio, `SELECT COUNT(*) FROM WsStrings` is above zero in
`WellStrap_ded1` and does not change in `WellStrap` when you load into
`ded1`.

## 11. Wellbore schematic (stage 2B)

This stage draws each wellbore from the records of step 10. Stop the site,
then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds three columns (no new tables) and tells each
tenant's default component types and plug types how they are drawn. Expected:
`OK   Host` and `OK   ded1`.

Then, signed in to `https://shared1.dev.localhost:44355` as that tenant's
administrator:

1. Open **Setup**, then **Lists**, and choose **Component types**. Expected:
   a **Drawn as** column; "Packer" is drawn as Packer and "Float shoe" as
   Shoe.
2. Open **Mesa Verde Unit # 9** and choose the **Schematic** tab (second,
   after Overview). Expected: a drawing from 0 ft to total depth with a depth
   scale on the left, formation names on the left, and labels on the right.
   The production casing stops well above total depth, and a liner hangs
   inside it from a liner hanger down to total depth. Tubing and rods run
   inside the casing; a blue line marks the fluid level.
3. Click the liner hanger on the drawing. Expected: its details appear beside
   the drawing with a link **Open on the Strings tab**.
4. Type a depth 500 ft above total depth in **From (ft)** and press Enter.
   Expected: the drawing shows only the bottom of the well, larger. Choose
   **Fit** to go back. Holding Ctrl and turning the mouse wheel over the
   drawing zooms too.
5. Open **Mesa Verde Unit # 10**, **Schematic**. Expected: no tubing; a
   bridge plug with hatched cement on top of it above the perforations, and
   a cement plug at surface.
6. Open **Mesa Verde Unit # 11**, **Schematic**. Click the tubing and note
   its "Run" date. Set **As of** to a date ten years ago. Expected: a note
   "Showing the well as of" that date, and the tubing's "Run" date is now an
   earlier one. Choose **Back to today**.
7. Open **Mesa Verde Unit # 12**, **Schematic**. Expected: red perforation
   marks above grey, crossed ones. Clear **Show closed perforations** and the
   grey ones go.
8. Open **Mesa Verde Unit # 16**, **Schematic**. Expected: small yellow
   warning triangles on the production casing; clicking it shows the warning
   that the casing is larger than the hole.
9. Open **Mesa Verde Unit # 2H**. If you loaded demo data before this stage,
   first go to **Overview**, choose **Edit** on wellbore 2, set
   **Sidetracked from** to "Wellbore 1 · Original hole" and **Kick-off point**
   to 5000, and save. Then on **Schematic** choose **Wellbore 2 · Sidetrack
   1**. Expected: the original hole's casing in grey from surface to the
   kick-off point, a dashed "Sidetrack window" line there, and below it the
   sidetrack's liner and perforations in full colour.
10. Tick **Show as a list**. Expected: the same items as a table, shallowest
    first.
11. Choose **Print**. Expected in the preview: one page with the well's name,
    operator, wellbore and date at the top and the drawing below, without the
    site's menus or buttons. Cancel, then choose **Download SVG**. Expected: a file
    named like `Mesa Verde Unit 2H schematic 2026-12-08.svg` that opens in a
    browser as the same drawing.

## 12. Battery gauging (stage 3A)

This stage adds tanks and meters to batteries, a daily entry sheet, and the
daily oil, water and gas each battery makes. Stop the site, then from the
repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds eleven tables and five columns on batteries, gives
each tenant the run ticket dispositions, and grants each tenant's `admin` role
the three new permissions (Gauging, entering, and closing periods). Expected:
`OK   Host` and `OK   ded1`.

Then sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator (sign out first if you were signed in, so the new permissions
are picked up). Expected: a **Gauging** item in the menu beside **Wells**.

1. Open **Setup**, then **Lists**. Expected: three new lists at the end of
   the choice: **Meter types**, **Purchasers and transporters**, and **Run
   ticket dispositions** (Sale, Transfer, Skim, Disposal, Other).
2. Open **Setup**, then **Demo data**. If this tenant's demo data was loaded
   before this stage, expected: **Add demo gauging**. Choose it and wait
   (about a minute). In a tenant with no wells, **Load demo data** now loads
   the gauging too.
3. Choose **Open the gauging list**, then the **←** button once, for
   yesterday. Expected: 12 batteries grouped by route, every one **Done**,
   with oil, water and gas. Press **→** (or the right arrow key). Expected:
   today, every battery **Not started**.
4. Open **Mesa Verde Central** for today. Expected: three oil tanks and a
   water tank, each with yesterday's gauge and barrels beside an empty cell,
   and a gas meter with yesterday's reading.
5. In the first tank's **Today** cell type a height a few inches above
   yesterday's, as feet and inches with a space (`10 6`). Expected: the
   height written back under the cell (`10' 6"`), its barrels beside it, and
   under **The day** an oil figure with its parts: stock today, less stock
   the day before. Press **Enter**. Expected: the cursor moves to the next
   cell.
6. Choose **Same as yesterday** on the other tanks, type a meter reading a
   little above yesterday's, and choose **Save**. Expected: "Saved.", the
   blue cells turn white, and **The day** reads "as saved" with the same
   figures.
7. Type `12 13` in a tank cell. Expected: the cell turns red with "Not a
   height", and **Save** is off. Choose **Discard changes**.
8. Choose **← Gauging**. Expected: Mesa Verde Central is **Done** for today
   with the figures just saved.
9. Open **Cottonwood North** for yesterday. Expected: no tanks or meters; its
   oil, water and gas are typed under **Direct entry**.
10. Open **Cottonwood South** and go back with the day button to a day about
    two months ago where the tank cells are empty and the barrels show
    **est.** (two days in a row, 59 and 60 days before the day you loaded).
    Expected: **The day** marks oil **est.** on those days and on the day
    after them, and not on the day before.
11. Open **Sand Creek East** for a day in last month. Expected: a note that
    the battery is closed through the end of last month. As the
    administrator you may still change it; a user without "Close periods"
    sees every cell read-only.
12. Open **Setup**, **Batteries**, and choose **Mesa Verde Central** by its
    name. Expected: its tanks (tank 1 on a strap table, "2 tables"), its
    meters, and **Closing**. Choose **Strap tables** on tank 1. Expected: two
    tables, the later one in force from 45 days before the load, with its
    rows as text and as a table.
13. Still there, choose **Recalculate this battery** and confirm. Expected:
    "Recalculated. Nothing needed changing."

Something to try once the above works: open one battery and day in two
browser windows, type in both, save the first and then the second. Expected:
the second is told the sheet was changed by someone else, and **Reload the
sheet** shows the first window's entries beside what was typed.

## 13. Well tests and injection (stage 3B)

This stage adds well tests and injection readings: a sheet for each under
**Gauging**, and a **Tests** and an **Injection** tab on a well. Stop the
site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds three tables. There are no new permissions: seeing
tests and injection needs **Gauging**, entering needs **Enter gauging**, and
changing a closed day needs **Close periods**, as for battery gauging.
Expected: `OK   Host` and `OK   ded1`.

Then sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Setup**, then **Demo data**. If this tenant's demo data was loaded
   before this stage, expected: **Add demo tests and injection**. Choose it
   and wait (up to a minute). In a tenant with no wells, **Load demo data**
   now loads these too.
2. Open **Gauging**. Expected: three views under the heading, **Batteries**,
   **Well tests** and **Injection**, with Batteries current.
3. Choose **Well tests**. Expected: the 12 batteries by route, each with its
   count of producing wells, how many were tested in the last 35 days (all
   or nearly all of them), and the date of its latest test.
4. Open **Mesa Verde Central**. Expected: its active producing wells, each
   with its last test (date, and oil / water / gas per day) and an empty row
   for today. Plugged and shut-in wells and the injection well are not
   listed.
5. On one well type an oil rate and a water rate. Expected: "bbl/d" under
   each, the cells turn blue, and the bar at the foot says "1 test not
   saved".
6. On another well type `6` in **Hours**, then `4.5` in **Oil** and `40` in
   **Gas**. Expected: under oil "bbl · 18.00 bbl/d" and under gas
   "MCF · 160.00 MCF/d". Type `25` in **Gas injected**. Expected: gas reads
   "60.00 MCF/d net".
7. On a third well type only `30` in **Hours**. Expected: the cell turns red
   with "With hours, type what was measured, or clear the hours." and
   **Save** is disabled. Empty the cell and choose **Save**. Expected:
   "Saved."
8. Choose **Clear** on one of the rows just saved, then **Save**. Expected:
   that test is gone and the row shows its earlier last test again.
9. Choose the well name **Mesa Verde Unit # 5**. Expected: its **Tests**
   tab, newest first, every test "over 6 h" in the **From** column. Open
   **Mesa Verde Unit # 1**, **Tests**. Expected: a **Completion** column
   with both zones, and one test of the lower zone marked **Not used** with
   a comment about a pump change. Open **Mesa Verde Unit # 8**, **Tests**.
   Expected: two tests three days apart, the later one "Retested after a
   hot oil treatment."
10. Choose **Add a test**, type rates, and save. Then **Edit** it: the date
    cannot be changed. **Delete** it and confirm.
11. Open **Gauging**, **Injection**, then the **←** button once, for
    yesterday. Expected: every active injection well by route, each read,
    and **Mesa Verde Unit # 4** twice: once for Water and once for CO2.
12. Choose **Today** (or **→**). Expected: every row empty, with
    yesterday's reading beside it. Type a reading a few hundred above the
    last one on one row. Expected: the difference under **Volume**. On
    another row type a reading below the last one. Expected: a red negative
    volume and "New meter? Put the old meter's last reading in Adjustment."
    Type the last reading in **Adjustment**. Expected: the volume turns
    positive. Choose **Save**.
13. Open **Mesa Verde Unit # 4**. Expected: an **Injection** tab (other
    wells do not have one). On it, about 65 to 70 days back, seven days of
    water marked "not read", each with about the same estimated volume as
    the day that was read after them; about 45 days back a reading with an adjustment and
    "Meter replaced."; and about 20 days back a red negative day, "Meter
    replaced. No adjustment entered yet."
14. **Edit** that negative day's reading and type the reading of the day
    before in **Adjustment**; save. Expected: the day turns into an ordinary
    day.
15. Open **Sand Creek East** under **Well tests** for a day in last month.
    Expected: the note that the battery is closed. An administrator may
    still change it; a user without **Close periods** sees it read-only.

## 14. Production and allocation (stage 4)

This stage says what each well made: every gauged day's battery production
is shared among the battery's wells by their latest tests. It adds a
**Production** page and a **Production** tab on a well. Stop the site, then
from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds two tables and one permission, **Production**,
which the tenant administrator role holds. Expected: `OK   Host` and
`OK   ded1`.

Two things a tenant created before this stage needs once:

- Open **Setup**, **Lists**, **Well statuses**. Tick **Include in
  allocation** on **Shut-in** and **Temporarily abandoned** and save each.
  New tenants have this already. With it ticked, a well shut in during a
  month stays on its battery's sheet with zero, and takes the battery's
  small volumes on the day after it went down if nothing else is producing.
- Days gauged before this stage are not shared out until something changes
  them. Either choose **Add demo allocations** (step 1 below), or open a
  battery's month under **Production** and choose **Recalculate**.

Then sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator (sign out first if you were signed in, so the new permission
takes effect).

1. Open **Setup**, then **Demo data**. If this tenant's demo data was loaded
   before this stage, expected: **Add demo allocations** (after **Add demo
   tests and injection**, if that is still offered: tests come first).
   Choose it and wait (up to a minute). In a tenant with no wells, **Load
   demo data** now does this too.
2. Open **Production** in the navigation. Expected: this month, the 12
   batteries by route, each with its count of wells, oil, water and gas
   allocated so far, and how many days were gauged. Use **←** for last
   month.
3. Open **Mesa Verde Central**. Expected: three parts. **Days** lists each
   day's battery production with the sum of the wells' tests and the
   difference beside it. **By well** is a grid of days by wells, with
   **Oil**, **Water** and **Gas** buttons; each day's row adds up to the
   battery's figure exactly. **Tests the wells are running on** lists each
   well's test in use and its share of oil.
4. Sign in to a tenant with a fresh demo load for the named cases (a tenant
   loaded before this stage has allocations but not these). On Mesa Verde
   Central, looking back over this month and last:
   - **Mesa Verde Unit # 5** reads "not here" for twenty days, starting
     about forty days ago: it was on Cottonwood North, whose month shows it
     for those days.
   - **Mesa Verde Unit # 7** shows zero for a week starting about thirty
     days ago: shut in.
   - About twenty-five days ago the upper zone of **Mesa Verde Unit # 1**
     was opened and waited ten days for its first test. Those days are amber
     on every well, with "a well has no test" and a link to the well tests
     sheet. Their production is not in any total, and the page says how
     many days its totals cover.
5. Choose **Recalculate**. Expected: a question with **Open days only**,
   **Closed days too** and **Cancel**. Choose **Open days only**. Expected:
   the same figures, since nothing changed.
6. Choose a well's name in the grid. Expected: its **Production** tab. A
   line chart of the last ninety days with **Oil**, **Water** and **Gas**
   buttons, with a shaded gap on any day that was not allocated; and **By
   month**, newest first, each month with its volumes and "N of M" days
   allocated (amber when some days are missing).
7. Choose a month's name. Expected: its days, each with the battery, the
   volumes, the test used and the share of oil. Open **Mesa Verde Unit # 1**
   and its **Production** tab. Expected: a **Completion** column with both
   zones.
8. Open **Gauging**, **Well tests**, and save a test for today on a Mesa
   Verde Central well with rates well above its last. Open the battery's
   month under **Production** again. Expected: from today on, that well's
   share is larger; earlier days are unchanged.
9. A user whose role does not hold **Production** sees neither the
   Production page nor the well's Production tab.

## 15. Access restrictions (stage 5)

This stage lets an administrator limit a user to part of the tenant: some
routes, batteries, leases, operators, foremen or superintendents. Nobody is
limited until you say so, so the upgrade changes nothing for existing users.
Stop the site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds two tables. There are no new permissions: setting a
user's access needs the permission to edit users. Expected: `OK   Host` and
`OK   ded1`.

Then sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator, in a tenant with demo data.

1. Open **Roles** and create a role named `Pumper` with **Wells**, **Edit
   wells**, **Gauging**, **Enter gauges, readings and run tickets** and **Production
   and allocation**, and without
   **Setup**, user or role management. Open **Users** and create a user
   `pumper.north` with that role and a password of your choosing.
2. Expected on **Users**: an **Access** column reading "Everything" on every
   row, and an **Access** button on every row but your own.
3. Choose **Access** on `pumper.north`. Expected: "Everything in this tenant"
   chosen and nothing else. Choose **Only what is assigned**. Expected: six
   pickers, and a line "This reaches no wells and no batteries."
4. In **Routes** type `loop` and add **North Loop** and **South Loop**.
   Expected: the line changes to a count of wells and batteries; note both
   numbers. Choose **Save**. Expected: the row reads "Limited: 2 routes".
5. Open **Access** again, remove both routes with their **×** and choose
   **Save**. Expected: a question, "This user will see no wells". Choose
   **Go back**, add the two routes again and save.
6. Note the address of a well that is not on either route: open **Wells**,
   filter by another route, open a well and copy its address.
7. Sign out and sign in as `pumper.north`. Open **Wells**. Expected: a line
   "Your access is limited to: North Loop, South Loop (routes). Wells
   elsewhere are not shown.", and the well count you noted in step 4.
8. Paste the address from step 6. Expected: "Well not found", the same as
   for an address that does not exist.
9. Open **Gauging**. Expected: only batteries on the two routes, or fed by a
   well on them; the count you noted in step 4. Open one, then **Well
   tests** for the same battery. If a well of another route flows to it,
   that well is listed and its name is not a link.
10. Open **Production**. Expected: the same batteries, and "All batteries"
    adds up only those.
11. Open one of your wells, choose **Record a change** and set its route to
    a route other than the two, then **Record change**. Expected: a question, "The well will leave
    your access". Choose **Go back**: nothing is saved. Choose **Record
    change** again, then **Save and leave**. Expected: you are back on
    **Wells** with one well fewer.
12. Choose **Add well** and give it a route other than the two. Expected:
    "You can only add wells inside your own access." Give it North Loop.
    Expected: it is created.
13. Sign in as the administrator again and switch `pumper.north` back to
    **Everything in this tenant**. Expected: the row reads "Everything";
    opening **Access** and choosing "Only what is assigned" again shows the
    two routes still there.

Two things to know:

- Do not give **Setup** to a limited user. Setup's lists of operators,
  leases and batteries are whole for anyone who holds it.
- Wells are matched on where they are today. A well moved off a route
  leaves that route's users, history included.

## 16. Surveys and trajectory (stage 6)

This stage records directional surveys and works out where each wellbore
goes: true vertical depth, how far north and east, and how sharply it turns.
Stop the site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade command adds two tables. There are no new permissions: surveys
are part of a well, so they follow the wells' view, edit and delete
permissions, and a limited user sees them only on wells they can see.

1. Open **Setup**, **Demo data**. Expected: an **Add demo surveys** button.
   (A tenant loaded fresh at this stage already has them and shows no
   button.) Choose it. Expected within a few seconds: a note that a few demo
   wells now have surveys, naming Mesa Verde Unit # 2H.
2. Open **Mesa Verde Unit # 2H** and its **Surveys** tab. Expected: a gyro
   survey under wellbore 1, and under the sidetrack a plan and an MWD survey,
   the MWD marked **Definitive**.
3. Choose the sidetrack's MWD survey. Expected: a summary (deepest station,
   greatest inclination close to 90°, greatest dogleg, "kicks off about",
   "lands about", lateral length), a **Section view** and a **Plan view**
   with the plan dashed and the original hole in grey, and the stations
   table with the entered columns (MD, inclination, azimuth) apart from the
   calculated ones (TVD, north, east, vertical section, dogleg).
4. Choose **Add a survey**: wellbore 1, type MWD, any date, and save. On
   the new survey's row choose **Stations**, paste these four lines and
   choose **Save stations**:

   ```
   MD	Incl	Azim
   0	0	0
   1000	1.5	45
   2000	abc	45
   ```

   Expected: nothing is saved; the dialog says `Line 4: "abc" is not a
   number.` Change `abc` to `3` and save. Expected: the survey lists 3
   stations. Delete that survey again.
5. Open the **Perforations** tab. Expected: a **TVD (ft)** column; for
   perforations out in the lateral the two ends come to nearly the same
   depth. Anything below the last survey station is marked **projected**.
   The **Overview** tab shows total depth with its TVD, and a line saying
   where the survey kicks off and lands.
6. Open the **Schematic** tab and choose the sidetrack. Expected: a **View**
   switch, **Straight** chosen and the drawing as before. Choose **Along the
   path**. Expected: the same casing, tubing and perforations laid along the
   curve and the lateral, with measured depth marked every 1,000 ft, true
   vertical depth up the side and vertical section along the bottom. It is
   to one scale, so a long lateral is a long thin drawing: type a **From**
   and **To** around the curve to look closer.
7. Choose anything on the bent drawing. Expected: the details panel ends
   with its true vertical depth and the inclination there. Tick **Show as a
   list**: the same items as in the straight view. **Download SVG** saves
   the bent drawing.
8. Open **Mesa Verde Unit # 3**, **Surveys**. Expected: one gyro survey that
   builds to about 35° and holds it; its perforations have TVDs several
   hundred feet less than their measured depths.
9. Open **Mesa Verde Unit # 4**, **Surveys**. Expected: an inclination-only
   survey with no azimuth, north or east columns and no plots. Its
   **Schematic** tab has no **View** switch: without direction there is
   nowhere to put the well except straight down. Its perforations still
   have TVDs.
10. One more demo well, a horizontal drilled as one hole, has a plan and a
    survey. The page does not name it: it is on another lease, among the
    wells whose numbers end in H. This step is optional.

Two things to know:

- A wellbore's path comes from the one survey marked definitive. A plan can
  never be definitive. Changing which survey is definitive changes every
  TVD shown for that wellbore at once; nothing is stored.
- A sidetrack's survey starts at its kick-off point and is placed on the
  parent's definitive survey. If the parent has none, the sidetrack is
  worked out as if it started at surface and the well shows a warning.

## 17. Field entry and starter roles (stage 7)

This stage adds a permission for what a pumper enters on a well, and gives
every tenant four roles to start from. Stop the site, then from the
repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds no tables. It adds one permission, **Enter field readings
on wells**, which the tenant administrator role holds, and it gives each
tenant the roles **Pumper**, **Engineer**, **Production clerk** and **Read
only**, except where the tenant already has a role of that name. No existing
role is changed. Expected: `OK   Host` and `OK   ded1`.

Then sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator (sign out first if you were signed in).

1. Open **Roles**. Expected: the four new roles beside `admin`. If you made
   a `Pumper` role in step 15, it is still yours, unchanged, and there is
   only one.
2. Open the permissions of **Read only**. Expected: Wells, Gauging and
   Production ticked and nothing beneath them. Open **Engineer**: under
   Wells, all three of **Enter field readings on wells**, **Edit wells** and
   **Delete wells**.
3. Open the permissions of **Pumper**. If it is the new starter role,
   expected: Wells with only **Enter field readings on wells** beneath it;
   Gauging with entering and without closing; Production. If it is your own
   from step 15, tick **Enter field readings on wells**, clear **Edit
   wells**, and save.
4. Give `pumper.north` the Pumper role only (or create a user with it),
   sign out, and sign in as that user.
5. Open one of the user's wells and its **Fluid levels** tab. Expected:
   **Add a fluid level**, and Edit and Delete on each row. Add one and
   delete it again.
6. Open **Strings**, then **Perforations**, then **Surveys**. Expected: the
   records, and no buttons to change them.
7. Open **Overview**. Expected: no **Record a change**, no **Edit
   identification**, no **Add a wellbore**; on the wellbore card a
   **Location** button. Choose it. Expected: a dialog with **General
   location** and **Driving directions** only. Type directions and save.
   Expected: the card shows them.
8. Sign in as the administrator again. On the same well's **Overview**,
   expected: **Edit** on the wellbore card (and no Location button); the
   full dialog shows the directions the pumper typed.

Two things to know:

- The starter roles are ordinary roles. Change or delete them as you like;
  an upgrade never puts one back.
- Recording a status change still needs **Edit wells**. A pumper who should
  mark wells down needs that permission until status changes have their own.

## 18. Reports (stage 8)

This stage adds the Reports page and thirty reports. Stop the site, then
from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds no tables. It adds one permission, **Reports**, which the
tenant administrator role holds. Expected: `OK   Host` and `OK   ded1`.

The four starter roles hold Reports in tenants created from now on. Roles
that already exist are never changed by an upgrade, so in the tenants you
have, open **Roles** and tick **Reports** on each role whose users should
run reports (the Pumper role from step 17, at least, for the last check
below).

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Expected: **Reports** in the navigation after Production. Open it.
   Expected: thirty reports under five headings (Battery production, Well
   production, Injection, Wells, Downhole), each with a line saying what it
   shows.
2. Open **Well list** and choose **Run**. Expected: the tenant's wells,
   with the number of rows above the table. Choose an operator or a lease in
   the filter bar and run again. Expected: fewer rows, and the filter named
   in words above them.
3. Open **Daily production**, choose a week you have gauged and one battery,
   and run. Expected: a row per day under the battery's heading, a subtotal
   and a total. Open **Production** for the same battery and days in another
   tab. Expected: the oil, water and gas figures agree day for day.
4. Choose **Print**. Expected: the browser's print preview shows the title,
   the dates and filters in words, who ran it and when, and the table,
   without the navigation or the filter bar. Cancel the preview.
5. Choose **Download Excel**. Expected: a workbook named for the report and
   its dates. Open it. Expected: the title, dates, filters, tenant and your
   name at the top, then one flat table with typed dates and numbers; the
   battery is a column, not a heading, so the table can be sorted and summed.
6. Open **Daily well production** for the same week. Expected: each well's
   share per day; grouped by battery, each battery's subtotal equals the
   battery's figure in step 3.
7. Open **Casing** as of today. Expected: each well's casing strings from
   the outside in.
8. Open **Injection, daily** for a week with injection readings. Expected:
   a row per day per injector, days between readings marked `est.`.
9. Open **Pre-pull**, type `Mesa Verde` in the well box, choose
   **Mesa Verde Unit # 5**, and run. Expected: a one-page sheet headed with
   the well, facts at the top, then tubing, rods, casing, perforations,
   plugs, fluid levels and recent tests, each saying so when there is none.
   Print preview shows the same sheet.
10. Open **Active wells by month** for the last twelve
    months. Expected: a row per month with counts.
11. Sign out and sign in as `pumper.north` (limited to a route in step 15,
    with Reports ticked on its role above). Run **Daily production** for the
    same week with no battery chosen. Expected: only that user's batteries,
    and totals that are theirs alone. Run **Well list**. Expected: only
    their wells. The battery filter offers only their batteries.

Three things to know:

- A report also needs the permission for what it reports on: someone
  without Production does not see the allocation reports in the list.
- On screen a report stops at 2,000 rows and says so; the workbook carries
  up to 100,000.
- A range of days may be up to 366 days, and a range of months up to 60.

## 19. Well events and downtime (stage 9)

This stage adds what happens to a well: when it went down and came back on,
why, what failed and the work day by day. A well that was down for part of
a day takes a smaller share of that day's production. Stop the site, then
from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds two tables (events and their daily log) and one column,
hours down, on each stored well-day. It adds two lists, **Event reasons**
and **Event statuses**, with starting entries, once per tenant. It adds no
permission and changes no stored allocation. Expected: `OK   Host` and
`OK   ded1`.

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Setup**, **Demo data**. Expected: **Add demo events**. Choose it
   and wait for the green note: two years of events, six wells down now.
2. Expected: **Events** in the navigation after Production. Open it.
   Expected: it opens on **Down now · 6**, longest down first, each with
   how long it has been down. Choose **Open**, then **All**. Expected: All
   shows a From and To date and every event, newest first.
3. On **All**, set From to a month ago and Category to Surface. Expected:
   short outages of a few hours. Note one well and its date; open its
   summary. Expected: the event's page under the well, with when it went
   down and came back and the hours down.
4. Open **Production**, that well's battery, the month of that date.
   Expected: in **By well**, the well's cell for that day says how many
   hours it was down. Its figure is smaller than on the days around it, the
   other wells' are a little larger, and the row still adds up to the
   battery's figure for the day.
5. Check one: the well's share is its test rate × (24 − hours down) ÷ 24,
   over the sum of the same for every well on the battery that day. The
   **Well allocations, daily** report for that battery and day lists each
   well's test, share and hours down.
6. Sign out and sign in as `pumper.north`. Open one of that user's wells
   that is up, and its **Events** tab. Expected: **Mark down**, and no
   **Add an event**. Choose it. Expected: a dialog with the time now, a
   reason and comments. Mark it down as of an hour ago. Expected: the row
   says **Down**, and the well's heading says "Down since" on every tab.
7. Open **Events**. Expected: the well is in Down now, and the count is one
   higher (for this user: only their wells are counted).
8. On the well's Events tab choose **Back on** and give a time half an hour
   ago. Expected: the row shows both times and 0.5 hours down, and the
   heading no longer says the well is down.
9. Open the event. Expected: **Edit times and reason** and **Delete**, and
   nothing else. Delete it: it was only a mark.
10. Sign in as the administrator. On a well, **Events**, choose **Add an
    event**. Give it a summary, a category, a down time two days ago, a
    back-on time yesterday, what failed and a depth. Save, open it, and
    choose **Add a day** twice. Expected: the daily log in date order.
11. Close a period on a battery (step 12), then add an event on one of its
    wells with downtime inside the closed days. Expected: the event's page
    says which days are in a closed period and were left as they were.
    On the battery's Production page choose **Recalculate** with closed
    days included (step 14). Expected: the note is gone and the days show
    the hours down.
12. Open **Reports**. Expected: **Downtime** and **Well events** under
    Wells, thirty-two reports in all. Run Downtime for the last thirty
    days. Expected: each well that was down, its hours and the percent of
    the range, with a subtotal per lease.
13. Open **Setup**, **Lists**. Expected: **Event reasons** and **Event
    statuses**. Add a reason. Expected: it is offered in Mark down.

Three things to know:

- A time is the time on the clock where the well is, as typed. Nothing
  converts it. A time more than five minutes ahead of the server's clock is
  refused as not having come yet, so a server whose clock is hours behind
  its users' refuses "now" until it catches up.
- An event never changes a closed day. Someone who may close periods has
  the days worked out again when that is wanted.
- A well tested for a full 24 hours on a day is taken as up all that day,
  whatever its events say; and a well whose status is not a producing one
  is handled by its status, as before.

## 20. Job costs and AFE (stage 10)

This stage adds what a job cost: lines of cost against the days of an
event's log, an AFE (the approved budget) on the event, and three reports.
Money is seen only by someone who holds a new permission. Stop the site,
then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds three tables (expense items, service companies and cost
lines) and three columns on an event (expense class, AFE number and AFE
amount). It adds two permissions, **Job costs** and **Edit job costs**, and
offers each tenant twenty starting expense items, once. It changes no event
and no role: the tenant administrator holds both permissions, and a role
made before this stage holds neither until you tick them. Expected:
`OK   Host` and `OK   ded1`.

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Setup**. Expected: **Expense items** and **Service companies**
   beside Lists. Open Expense items. Expected: twenty, from Rig time to
   Other, each with a code. The codes are made up; change them to your own
   or clear them.
2. Open **Setup**, **Demo data**. Expected: **Add demo job costs** (after
   the demo events of step 19 are in). Choose it and wait for the green
   note. Open Service companies. Expected: three.
3. Open the administration pages, **Roles**. On **Engineer** tick **Job
   costs** and **Edit job costs**; on **Production clerk** tick **Job
   costs**. (A tenant created from this stage on starts that way.)
4. Open **Events**, **All**, a year back, Category Subsurface. Open an
   event whose summary is a pump change or a tubing leak and that has a
   daily log. Expected: under the event and its log, a **Costs** card: what
   has been spent, and under each day of the log its lines and the day's
   total.
5. Check one day: add up its lines. Expected: the day's total. Add up the
   days. Expected: Spent, and the Total row. Add up **By expense item**.
   Expected: the same figure. A credit is in parentheses and counts as
   less.
6. Choose **Add a cost** on a day. Pick an expense item, type `1,250.00`,
   save. Expected: the day's total and Spent are 1,250.00 higher. Edit the
   line to `-200` and save. Expected: it shows as (200.00) and the totals
   fall. Delete it.
7. Try an amount of `0`, then `12.345`. Expected: each is refused on the
   screen, in words, and nothing is sent.
8. Choose **Add an AFE** (or **Edit AFE**). Give a number and an amount a
   little above Spent. Expected: four tiles, AFE amount, Spent, Remaining
   and Of the AFE, and a bar. Edit the AFE to an amount below Spent.
   Expected: **Over** in red in place of Remaining, and a red bar.
9. Open another event with a log and give it the same AFE number, typed in
   lower case, with no amount. Expected: both events say the AFE is also on
   one other event, and what the two have spent against the one amount.
10. On the event choose **Edit**. Expected: **Expense class** at the foot
    of the dialog. Set it to Workover. Expected: the event's facts show the
    class and the AFE number.
11. Add a day to the log (step 19). Expected: on the new day, **Copy
    from…**. Choose it and a day to copy. Expected: that day's lines on the
    new day. Delete the day from the log. Expected: the question says how
    many cost lines go with it.
12. Open the well's **Events** tab. Expected: a **Cost** column, with a
    figure on the events that have costs.
13. Open **Reports**. Expected: a group **Job costs** after Wells with
    **Job cost summary**, **Costs by expense item** and **Daily job
    costs**: thirty-five reports in all. Run the summary for the last year.
    Expected: each job with costs or an AFE, a subtotal of Spent per lease,
    and no total under AFE amount or Remaining (one AFE on two jobs is one
    budget). Run Costs by expense item with subtotals by lease. Expected:
    its total equals the summary's only when both cover the same work:
    the summary goes by the event's date, the other two by the date of the
    work.
14. Sign out and sign in as `pumper.north`. Open one of that user's wells,
    its Events tab and an event. Expected: no Cost column, no Costs card,
    no Job costs group on Reports, and no dollar figure anywhere. The AFE
    number and expense class, which are not money, still show.
15. Sign in as a user with the Production clerk role. Expected: the Costs
    card with every figure and no buttons.

Three things to know:

- An amount is dollars and cents and is never rounded: a line with more
  than two decimals is refused. No currency is stored.
- A day of the log, or an event, that has cost lines can be deleted only
  by someone who holds Edit job costs, and the lines go with it. Deleting a
  well removes its events and their costs.
- An expense item or service company that is used on a cost cannot be
  deleted. Make it inactive: it stays on the lines that have it and is no
  longer offered.

## 21. Net production, partners and targets (stage 11)

This stage puts a completion's interests to use: a well's production can
be read gross or net, a well lists its partners, a completion can carry a
daily target, and six reports set production against both. Stop the site,
then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds three tables (partners, partners in wells, and targets).
It changes nothing that exists, adds no permission and changes no role.
Expected: `OK   Host` and `OK   ded1`.

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Setup**, **Demo data**. Expected: **Add demo partners and
   targets**. Choose it and wait for the green note.
2. Open **Setup**. Expected: **Partners** beside Lists. Open it.
   Expected: twelve partners, the operator among them, each with the
   number of wells it is in.
3. Open any demo well. Expected: on the Overview, under the completions, a
   **Partners** card with one to three partners, each interest as a
   percentage, and a total. On most wells the total is 100%.
4. Choose **Add a partner**, pick one, give `0.04` and save. Expected: the
   total rises by 4%, and above 100% a yellow line says the interests add
   up to more than the whole well. It still saved. Choose **Remove** on
   the line you added.
5. Open the **Reports** page and run **Partners by well**. Find a well
   whose lines add up to 104%: the demo data has two.
6. Open a producing demo well's **Production** tab. Expected: **Gross**
   and **Net** above the chart. Choose Net. Expected: `view=net` in the
   address, a line giving the interests used, "Net" in every heading, and
   smaller figures. Check one month: net oil is the gross oil times the
   net oil interest shown on the Overview, to the cent or within a cent.
   Net water uses the working interest.
7. Open a month. Expected: the days are net too. Choose Gross. Expected:
   the figures of step 14.
8. Run the **Targets** report for the last year to find wells that have
   targets. Open one of them, its Production tab. Expected: a **Targets** card with four quarters, the
   last one "until changed", and in By month two more columns, **Oil
   target** and **Against target**: the difference and the percentage,
   red when under and green when over.
9. Check a month by hand: the target is the daily figure times the days
   allocated, not the days in the month.
10. On a well with no targets choose **Add a target**: from the first of
    last month, oil a little above what the well makes, no end. Save.
    Expected: last month and this month gain a target, and this month's
    counts only the days allocated so far.
11. Add another target from the first of this month. Expected: before
    saving, the dialog says the earlier target will end on the last day of
    last month; after saving it has.
12. Add a target that starts before one that is there and has no end.
    Expected: refused, in words, naming the target in the way.
13. Open a well that has no interests (edit a completion and clear them
    if every demo well has them). Choose Net. Expected: dashes where the
    net figures would be, a line saying which interests are missing, and
    no gross figure under a net heading.
14. Run **Production against target** for last month, Volumes **Net**.
    Expected: wells with targets, oil, gas and water each beside its
    target, a subtotal per lease whose percentage is the lease's oil over
    the lease's target (not an average), and under the table a line
    counting any well left out of the net totals for want of an interest.
    Run it Gross and compare one well with its Production tab.
15. Run **Net production, monthly**, **Targets** and **Interests**.
    Expected: forty-one reports in all.
16. Sign in as `pumper.north`. Expected: Partners on the wells that user
    can open, and none of another route's wells in Partners by well.

Three things to know:

- A completion has one set of interests, and it is applied to every day.
  Changing an interest changes the net figures of every past month too.
- Net figures are worked out when a page or report asks; nothing net is
  stored. A missing interest shows blank, never zero and never the gross
  figure.
- Production is set against a target over the days that had a target and
  were allocated. A day the well was shut in counts, so a well that is
  down shows a shortfall. A day the battery was not gauged counts on
  neither side.

## 22. Daily drilling reports (stage 12)

This stage records the drilling of a well: a drilling job is a well event
with a daily report for each day, a time log, a bit record and stage 10's
costs. Stop the site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds six tables (drilling operations, drilling jobs, drilling
days, time-log lines, bits and bit runs), three columns to a wellbore and
one to an expense item. It gives each tenant the list of drilling
operations. It changes nothing else that exists, adds no permission and
changes no role. Expected: `OK   Host` and `OK   ded1`.

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Setup**, **Demo data**. Expected: **Add demo drilling jobs**.
   Choose it and wait for the green note.
2. Open **Setup**. Expected: **Drilling operations** after Service
   companies, with twenty-one operations. Open **Expense items**, edit
   one. Expected: a **Drilling class** picker.
3. From the green note open the **Drilling days** report and run it for
   the last three years (a year at a time if it asks for less). Expected:
   two wells, nine to twelve days each. Open one of those wells, its
   **Events** tab. Expected: an event **Drill new well** with Drilling in
   the Category column and nothing in the down-time columns.
4. Open it. Expected: the job's facts (wellbore, rig contractor, rig,
   supervisor, spud, reached TD, proposed depth), then **Daily reports**
   with a line a day: depth, made today, present operations, mud weight,
   hours of 24.0, cost and cost to date. Then a **Depth against days**
   chart with the proposed depth dashed, **Bits** with three bits and
   their feet, hours and feet per hour, and **Costs** with an AFE.
5. On the Costs card choose **By class**. Expected: Intangible drilling
   and Tangible drilling, adding up to Spent.
6. Choose a report number. Expected: the day's page, **Report 5** and its
   date, the rig below it, then The day, Mud check, Time log, Bits that
   ran and Costs today. The time log's hours add up to 24.00 and the last
   lines are marked **next day**.
7. Choose **Add a line** on a day whose log you first shorten by deleting
   its last line. Type an end time earlier than the day's start, say
   `05:30`. Expected: under the field, "Next day" and the hours it adds,
   before you save. Save. Expected: the line is last, and the day's hours
   on the job's page follow.
8. Try a second line ending at the same time. Expected: refused, in
   words. Try `05:40`. Expected: refused: the log is kept to the quarter
   hour.
9. Choose **Edit** on the day and move **Day starts** to `07:00` on a day
   that has a line ending at 6:30 AM. Expected: refused. On a day without
   one it saves, and every line keeps its clock time.
10. Choose **Print**. Expected: the morning report, with no buttons.
11. Back on the job, **Edit** a bit and give it a depth out 40 ft deeper.
    Expected: it saves, and a line under the table says its runs add up
    to less than depth in to depth out.
12. Choose **Edit** on the job and try to change its Category. Expected:
    refused: it has drilling records.
13. On any other well choose **Add an event**, Category **Drilling**.
    Expected: Wellbore (chosen already when the well has one), Rig
    contractor, Rig, Supervisor and Proposed depth, and no down time,
    reason or failure fields. Save, add a day, and open it from its
    number.
14. Open that well's **Overview**, edit its wellbore and give a **Spud
    date**. Expected: the date on the wellbore's card, and on the job's
    page days counted from it.
15. Run **Drilling time by operation** and **Bit record**. Expected:
    hours by operation with each one's share of the job, and the three
    bits. Forty-four reports in all, three of them under **Drilling**.
16. Sign in as a user without Job costs (the Pumper role). Expected: the
    job's page has no Cost columns and no Costs card, the day's page no
    Costs today, and its print none either.

Three things to know:

- A drilling job is not down time. It takes no part in allocation, and a
  pumper cannot change it.
- Hours are never typed in a time log. A line runs from the end of the
  line before it, and the day's hours are where the last line ends.
- A report's number is its place among the job's days by date. Adding a
  day in between renumbers the days after it.

## 23. The monthly regulatory statement (stage 13)

This stage works out, for a month, what each regulatory ID made and where
it went, from the production already stored. Stop the site, then from the
repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds one table (disposition codes) and four columns: two on a
list entry, one on a lease and one on a battery. It gives each tenant
twelve oil codes and nine gas codes. It changes nothing else that exists,
adds no permission and changes no role. Expected: `OK   Host` and
`OK   ded1`.

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Reports**. Expected: a group **Regulatory** with **Regulatory
   month** at its head and three reports. Forty-seven reports in all.
2. Open **Regulatory month**. It opens on last month; if the demo
   gauging does not reach that month, pick one it does. Expected, before
   any setup: under **Ready or not**, an amber **Oil and gas with no
   code** card with barrels and MCF, and **Production with no regulatory
   ID** with a count of wells. In the statement, lines whose Regulatory
   ID is **none**, with everything that left under **No code**.
3. Choose each amber card. Expected: its list opens under the cards, one
   list at a time, and each line links to where it is put right.
4. Open **Setup**, **Demo data**. Expected: **Add demo regulatory
   setup**. Choose it and wait for the green note, then **Open the
   regulatory month**.
5. Expected now: a line for each lease with a five-digit ID and a
   district, nothing under No code, and no wells without an ID. One
   battery still has **Battery days not allocated**, and a line **Not
   allocated** for what those days made and moved: the demo leaves those
   days unallocated on purpose.
6. Check a line: Opening plus Production less Dispositions and No code is
   Closing. Open **Production**, that battery and that month, and compare
   the month's oil and gas with the battery's lines added together.
7. Open **Setup**, **Disposition codes**. Expected: an Oil table and a
   Gas table; Truck and Processing plant carry **Direct entry**. Choose
   **New code**, product Oil, tick **Direct-entry oil goes to this
   code**. Expected: a line saying Truck has it now and loses it. Cancel.
8. Edit Pipeline and give it the code `1`. Expected: refused beside Code,
   since Truck is 1. Truck has no Delete, because the Sale disposition
   uses it.
9. Open **Setup**, **Lists**, **Meter types**. Expected: an Oil code and
   a Gas code column. Edit Orifice and set its gas code to None. Back on
   the Regulatory month, expected: the gas that went through Orifice
   meters under No code, and a line for it in the amber card that links
   to Lists. Put the code back.
10. Choose **Run ticket dispositions** in Lists. Expected: one Code
    column; **Other** has none.
11. Open **Setup**, **Leases**, edit one. Expected: **Regulatory
    district**. Open **Batteries**, edit one. Expected: **Commingle
    permit**.
12. On the Regulatory month choose an **Operator** and **Show**.
    Expected: only that operator's batteries, and the choice in the
    address.
13. Choose **Download file**. Expected: `regulatory-YYYY-MM.csv`, a
    heading line, then a line for each line of the statement, with a
    column for each code.
14. Open **Monthly oil statement** from the links under the statement.
    Expected: the same lines for that month, with the notes of Ready or
    not under them. Set From month one month earlier and run. Expected: a
    statement for each month under its own heading.
15. Open **Dispositions by code**. Expected: a line for each code an ID
    used, with From meters, From tickets and From direct entry.
16. Sign in as a user limited to one route. Expected: only the lines of
    their wells, a note that the statement is partial, and no Not
    allocated line.

Four things to know:

- Nothing is stored. The statement is worked out from the battery days,
  meter volumes, run tickets, direct entry and allocations each time it
  is opened, so it cannot disagree with Production.
- A line is a regulatory ID on a battery. The ID is the completion's,
  else the well's, else the lease's.
- A volume is never left out. With no code it is under No code; with no
  ID it is on the **none** line; on a day nobody was allocated it is on
  the battery's **Not allocated** line.
- The file is WellStrap's own plain layout. It is not any agency's upload
  format, and nothing is sent anywhere.

## 24. Pumping units and their inspections (stage 14)

This stage records the pumping unit and motor standing over a well, and
the inspections made of it. Stop the site, then from the repository root:

```powershell
dotnet run --project src/WellheadDynamics.WellStrap.DbMigrator
cd react
npm install
npm run build
cd ..
dotnet run --project src/WellheadDynamics.WellStrap.HttpApi.Host
```

The upgrade adds two tables (pumping units and their inspections). It
changes nothing that exists, adds no permission and changes no role.
Expected: `OK   Host` and `OK   ded1`.

Sign in to `https://shared1.dev.localhost:44355` as that tenant's
administrator.

1. Open **Setup**, **Demo data**. Expected: **Add demo pumping units**.
   Choose it and wait for the green note.
2. Choose **Open the pumping units report**. Expected: a line for about
   every third demo well: unit, stroke, gear ratio, motor, expected spm,
   last inspected, worst and due. Fifty reports in all.
3. Open one of those wells and its **Pumping unit** tab, between Fluid
   levels and Surveys. Expected: a Due or Overdue badge, four figures
   (expected speed, last inspected, last well test, stroke in use), three
   cards (Unit, Motor and drive, Counterweights), and the inspections
   newest first.
4. Check the expected speed by hand: motor rpm times motor sheave,
   divided by unit sheave times gear ratio.
5. Choose **Add an inspection**. Expected: today's date, and twelve
   parts, each Not checked. Mark one Poor and one Fair, choose **Mark the
   rest Good**. Expected: the two you marked are left alone. Save.
   Expected: the inspection first in the list with **Poor** and the two
   parts named, and the Due date a year from today.
6. Add another inspection on the same date. Expected: refused beside
   Date.
7. Choose **Edit unit**. Clear Peak torque, Structure and Maximum stroke,
   click into Designation and out again. Expected: the three filled from
   the designation. Change Stroke in use to one not offered by typing in
   the strokes box first. Expected: the picker offers only the strokes
   listed.
8. Change Unit sheave and watch **Expected speed** under Belt size.
   Cancel.
9. Choose **Take off**, tick **Start a new unit from this one's motor
   and drive**, and **Take off**. Expected: the Add dialog opens set on
   the next day, with the motor and belts filled and the unit itself
   empty. Type a maker and save. Expected: the new unit stands, and the
   old one is under **Earlier units**, where **Open** shows its cards and
   inspections.
10. Add a unit whose Set on is before the old one was taken off.
    Expected: refused, naming the unit that stood then.
11. Open a well that has no unit. Expected: "No pumping unit is recorded
    on this completion." and **Add a pumping unit**. A unit can be saved
    with nothing but its Set on date.
12. Open **Setup**, **Pumping units**. Change the interval to 6 and save.
    Back on a well, expected: its Due date six months after its last
    inspection. Put it back to 12.
13. Open **Reports**, **Pumping units due**. Expected: the most overdue
    first, and units never inspected marked so.
14. Open **Pumping unit inspections**, set From month two years back,
    and choose **Only those with a Poor part**. Expected: only those.
15. Sign in as a pumper (Field entry, not Edit wells). Expected on the
    Pumping unit tab: **Add an inspection** and Edit on each inspection,
    and no Edit unit, Take off or delete.
16. Sign in as a user limited to one route. Expected: wells of other
    routes are not found, and their units are in no report.

Four things to know:

- The unit and the visit are two records. The nameplate is typed once on
  the unit; an inspection holds only what was measured and seen.
- A completion has one unit at a time. Taking a unit off keeps it and its
  inspections; deleting it removes both.
- A grade is what a person saw. Not checked is not Good, and nothing is
  graded by the program.
- Nothing here touches production, status or allocation.

## 25. Graphs (stage 16)

Needs demo data (step 9) and a user who may see production and gauging.

1. Open a demo well that produces and choose **Production**. Expected:
   **Production history** above the months, with oil as a solid green
   line, water dashed blue and gas dotted red, and **90 days** and
   **Linear** pressed.
2. Choose **3 years**, then **Log**. Expected: one point a month, the
   axis marked 10, 20, 50, 100, and `range=years3&scale=log` in the
   address. Reload the page. Expected: the same graph.
3. Untick **Show Water**. Expected: the water line goes and the axis
   fits what is left. Untick gas. Expected: the oil switch can no longer
   be unticked.
4. On a well with a target (step 21), look at 90 days in **Gross**.
   Expected: a thin line at the target. Choose **Net**. Expected: the
   line is gone and the legend says targets are gross.
5. Choose **Tests**. Expected: **Tests over time** above the table, one
   mark for each test. A test not used for allocation has an open mark.
6. Choose **Fluid levels** on a well with two or more. Expected:
   **Fluid level over time** with depth running downward: a deeper
   level is lower on the page.
7. Open **Production**, then a battery. Expected: **The month as a
   graph** above the days, with the axis running to the end of the
   month and any day not allocated shaded.
8. Print the battery's month (Ctrl+P, preview is enough). Expected: the
   graph in grey with its lines told apart by dash and mark, and under
   it a table with every day's figures.
9. Narrow the window to a phone's width on the well's Production tab.
   Expected: the graph keeps its size and scrolls sideways.

## 26. Time zones (stage 17)

Needs the host administrator, and a tenant user who holds Setup.

1. Signed in on the host side, choose **Tenants**, then **New tenant**.
   Expected: a required **Time zone** field standing on the server's
   zone, with seven named zones and **Other…**.
2. Choose a zone several hours away from the server's and create the
   tenant. Expected: the list shows the zone by name in the **Time
   zone** column. A tenant made before this stage shows **Not set: the
   server's** and the server's zone.
3. Sign in to the new tenant and choose **Setup**, then **Time zone**.
   Expected: the zone, the time there now with the zone's short name,
   and today's date there. Compare them with a clock for that zone.
4. Load the demo data (step 9), then open **Gauging** at an hour when
   the tenant's date and the server's differ. Expected: the page opens
   on the tenant's day, and the next day cannot be chosen.
5. On a producing well choose **Mark down**. Expected: the date and
   time are the tenant's now, and the zone is named under **Time**.
   Type a time an hour ahead and save. Expected: "That time has not come
   yet. It is" followed by the tenant's time and zone.
6. Mark the well down from two hours ago. Expected: about 2.0 hours
   down on the Events tab, whatever zone the server or the device is in.
7. In **Setup**, **Time zone**, choose **Change**. Expected: a note
   that dates and times already entered keep their values. Choose
   another zone and save. Expected: the time there now moves; the
   event's **Down from** on the well reads exactly as before, and its
   hours down have changed by the difference between the zones.
8. Run any report. Expected: "Run", the tenant's date and time, and the
   zone's short name, on screen, on the printed page and in the first
   rows of the Excel file.
9. On a tenant with no zone set, open **Setup**, **Time zone**.
   Expected: **not set: using the server's**, and **Set the time zone**.

## 27. Changing well status only (stage 19)

Needs demo data (step 9), a tenant administrator, and a second user.

1. As the administrator choose **Roles**. Expected: a **Foreman** role
   beside the others. Open its permissions. Expected: under Wells,
   **Change well status** is ticked and **Edit wells** is not. (A tenant
   created before this stage gains Foreman the next time the application
   starts or its data is seeded, unless it already has a role of that
   name.)
2. Give the second user the Foreman role and sign in as them. Open a
   producing demo well. Expected: on the completion, one button, **Change
   status**. No **Record a change**, **Edit**, **Correct** or **Delete**.
3. Choose **Change status**. Expected: a dialog with **From** (today),
   **Status** and **Comments**, and nothing about the battery, the route
   or the people. The status the well is in is not offered.
4. Choose a shut-in status, type a comment and save. Expected: the status
   changes; a new line heads the history with the same class, lift,
   battery, route and foreman as the line under it.
5. Change the status again with the same date. Expected: a refusal saying
   there is already an entry with that date, shown in the dialog.
6. As the administrator choose **Setup**, **Lists**, **Statuses**.
   Expected: a column **Status-only users may set**, Yes on every line.
   Edit the plugged status and untick **May be set by someone who can only
   change status**.
7. As the foreman open **Change status** again. Expected: the plugged
   status is no longer offered. As the administrator, **Record a change**
   on the same well still offers it.
8. Open **Production** for the well's battery and month. Expected: from
   the date of the shut-in the well takes no share, exactly as when the
   change is made with **Record a change**.

## 28. Dated interests (stage 20)

Needs demo data loaded after this stage (step 9), and someone with Edit
wells. Before upgrading a database that already has wells, back it up:
this stage's migration moves each completion's interests into a new
table and drops the three old columns.

1. Open **Setup**, **Batteries** and note the battery **Sand Creek East**,
   whose gauging is closed through the end of last month. Open **Reports**,
   **Interests**, and run it. Expected: an **As of** date (today) and a
   **Since** column. Three wells on that battery show a **Since** date of
   the first of the month four months back.
2. Open one of those three wells. Expected: under the completion's status
   history, an **Interests** section with the interests in force, **Since**,
   and two entries, the newer with the smaller share and a comment.
3. Open the well's **Production** tab and choose **Net**. Expected: a line
   saying these are today's interests and the date they changed. The
   months before the change show a larger net share of the same gross
   volume than the months after.
4. Run the **Interests** report again with **As of** set to the day before
   the change. Expected: the three wells show their earlier, larger
   interests and the earlier **Since** date.
5. Run **Net production, monthly** for a range that covers the change.
   Expected: the month of the change shows its date under **Interest
   changed**; other months show nothing there.
6. Back on the well choose **Record a change of interest**. Expected: the
   dialog opens on today with the interests in force filled in. Set
   **From** to a day last month. Expected: a note that gauging at Sand
   Creek East is closed through its date, that net figures for the closed
   days will change and gross figures will not. Change the working
   interest and save. Expected: a third entry, and the net figures on the
   Production tab from that day move; gross figures do not.
7. Record a change with the same date again. Expected: a refusal saying
   there is already an entry of interests with this date.
8. Choose **Correct** on the entry just made, change its date and save;
   then **Delete** it. Expected: each asks or saves as its name says, and
   the net figures return to what they were in step 3.
9. Choose **Edit** on the completion. Expected: no interest fields. Choose
   **Add a completion** on the wellbore. Expected: the three interest
   fields, with a line saying they become its first entry.
10. On a database upgraded from before this stage, open any well that had
    interests. Expected: one entry, dated the completion's first record,
    with the interests it had; its net figures are what they were.

## 29. More ways to limit a user (stage 26)

Step 15 limited a user by route, foreman, battery, lease or operator. A
user can now also be limited by area office, engineer, well group, status,
and by wells named one by one. No migration comes with this stage.

1. As the tenant's administrator, open Setup → Lists and add a status
   "To be plugged". Open two wells and change the status of each to it.
2. Open Users, make a user `crew` with the Foreman role (it may change a well's
   status), and press Access
   on their row.
   Expected: under the six pickers there is a heading "More ways" with
   Area offices, Engineers, Well groups, Statuses and Single wells.
3. Choose "Only what is assigned". Under Statuses add "To be plugged".
   In Single wells type two letters of another well's lease name.
   Expected: up to twenty matches drop down; pick one and it is listed
   underneath with Remove beside it. Typing the same letters again shows
   it as "already added". The line above the buttons says "This reaches
   3 wells" and however many batteries those wells feed.
4. Save. Expected: the Users list shows "Limited: 1 status, 1 well".
5. Sign in as `crew`. Expected: the note at the top of Wells reads "Your
   access is limited to: To be plugged (status); <lease> # <number>
   (well)", and the list holds exactly the three wells. Opening any other
   well by its address answers "not found".
6. Still as `crew`, open one of the two wells, press Change status and
   choose another status.
   Expected: a question, "The well will leave your access". Go back
   changes nothing. Save and leave saves it and returns to the list, which
   now holds two wells. The named well would stay whatever its status.
7. As the administrator, delete the status "To be plugged" (first move the
   remaining well off it). Expected: `crew` is still limited, now to the
   one named well; deleting what is assigned never widens what a user
   sees.

## 30. A forgotten password (stage 29)

On a developer's machine the site sends no mail. Its development
settings name the provider `Log`, which writes each message to the
site's log, so the link in it can be followed from there.

1. Sign out. On a tenant's sign-in page press **Forgot password?**, give
   the tenant administrator's address, and press **Send the link**. You
   land on **Check your mail**.
2. In the site's log (the console, or `Logs/logs-<date>.txt`) find the
   line beginning "Mail is written here and not sent". Under it is the
   message. Its link is at the tenant's own address.
3. Open the link. Choose a new password. Sign in with it; the old one no
   longer works.
4. Open the same link again. It says the link no longer works and offers
   to send a new one.
5. Ask again, for an address nobody has. The page is the same as in
   step 1, and the log holds no message.
6. On the host side, signed in as the host administrator, open
   **Email**. It says mail goes to the site's log. **Send a test
   message** writes the test message there too.
7. To see the site with no mail at all, take the `Email` block out of
   `appsettings.Development.json` and restart. The sign-in page has no "Forgot
   password?" link, `/Account/ForgotPassword` says the site cannot send
   mail and shows no form, and **Email** says nothing is set up. Put the
   block back afterwards.

Sending for real needs a mail service or a mail server; see "Mail" in
`production-settings.md`.

## 31. What failed, and which wells keep failing (stage 32)

What failed on a well event and why are picked from two lists the tenant
keeps, so the same failure is counted as one thing.

1. Sign in to a tenant with the demo data. Open **Setup**, then
   **Lists**, and choose **What failed**: thirteen entries, from Rods to
   Other. **Failure causes** has ten, from Corrosion to Unknown. Add an
   entry to one, then make it inactive.
2. Open a well's **Events**, open a rig job and press **Edit**. **What
   failed** and **Cause** are pick lists in the order Setup keeps them;
   the entry you made inactive is not offered. Pick a cause and save.
3. In Setup, make inactive an entry that the event you just saved uses.
   Edit the event again: its own entry is still there, marked "(no
   longer offered)", and saving keeps it.
4. Try to delete an entry an event uses. It is refused.
5. Open **Reports** and run **Failures** for the last year. It is
   grouped by what failed, with a line for each cause: failures, wells,
   days down and job cost. Something with no cause picked reads "(not
   given)".
6. Run **Failure frequency by well** for the same year. The wells that
   fail most are first; a well whose last two failures were under ninety
   days apart has "Failed again within 90 days" beside it. Fifty-two
   reports in all.
7. Sign in as someone who may see events and not job costs, and run
   **Failures** again. The Job cost column is empty.

A tenant made before this stage gets the two lists on its next upgrade.
Anything that had been typed as what failed or the cause becomes a list
entry then: one that matches an entry uses it, and one that matches
none becomes an inactive entry of its own, to rename or make active.

## 32. Today: what needs a look this morning (stage 33)

A tenant's home page is **Today**. The host side keeps its welcome.

1. Sign in to a tenant with the demo data. The page that opens is
   **Today**, and **Today** is first in the top bar. Its head line gives
   the date, when it was worked out by the tenant's clock, and how many
   things across how many wells.
2. Six cards: **Down now**, **No gauge yesterday**, **Well tests
   overdue**, **Under target**, **Pumping units due** and **Failed
   again**. Each has a count, its first five lines, and "and N more"
   when there are more. With the demo data every card has something:
   six wells are down, and one battery's gauges for yesterday have not
   been turned in.
3. On **Down now**, wells down more than seven days carry "over 7
   days". Press a well's name: its page opens. Press **See all events**:
   the events list opens on what is down now.
4. On **No gauge yesterday**, press the battery's name. Yesterday's
   gauge sheet for it opens. Enter the gauges and go back to Today: the
   card has one battery fewer.
5. Press a card's report link, such as **Missing gauges report**. The
   report opens already run for the days the card used, and lists the
   same things.
6. Open **Setup**, then **Today's limits**. Change "Days down before a
   well is marked" to 2 and save. Back on Today, more wells are marked.
   Type 400 and save: it is refused, "Days down before a well is marked
   must be from 1 to 365." Press **Back to 7, 90 and 20**.
7. Sign in as someone limited to one route. Today counts only that
   route's wells, in every card and in the head line.
8. Sign in as someone who may see wells and gauging but not production.
   There is no Under target card. Someone who may not run reports has
   the cards and no report links.

Nothing on the page is stored: it is worked out each time it is opened.
A card and the report it leads to give the same number for the same
person and day.

## 33. Mail on a schedule (stage 34)

Each person can have the Today page or a report mailed to them. In
development mail is written to the log instead of sent
(`Email:Provider` is `Log`), so every message below appears in the
site's log.

1. Sign in to a tenant with the demo data. At the top right, beside your
   name, press **My mail**. It says where mail goes (the address on your
   account) and by whose clock, and that nothing is scheduled.
2. Press **Add**. Leave **Today**, **Daily**, **6:00 AM** and Monday to
   Friday, and save. The line reads "Weekdays at 6:00 AM" with the next
   time it goes.
3. Press **Send now** on the line. Under "Sent in the last 30 days" a
   line says **Sent** and how many things across how many wells. The
   log holds the message: the six cards as the Today page shows them,
   with the same counts.
4. Open **Reports**, run **Failures** for a lease, and press **Mail me
   this**. The dialog has the report and the lease filled in. Choose
   **Weekly**, **Monday**, and save. On **My mail** the line reads
   "Failures", "Lease: …", "Weekly, Monday at 6:00 AM" and "Covers the
   seven days before the day it is sent."
5. Press **Send now** on it. The message in the log covers the seven
   days to yesterday, whatever dates the report was run with.
6. Add **Today** again at the same hour and days: it is refused, "You
   already have this scheduled at that time."
7. To see one go by itself: press **Change** on the Today line, pick the
   hour that is about to start, and wait. Within five minutes of the
   hour a **Sent** line appears and the message is in the log, once.
8. Open **Setup**, then **Scheduled mail**. Both lines are listed under
   your name with what became of each last. Turn **Send scheduled mail**
   off. **My mail** now says the organization has it turned off, and
   **Send now** is refused. Turn it on again.
9. Sign in as someone limited to one route and send their Today. The
   message counts and names only that route's wells.
10. Press **Stop** on a line. It goes; the lines under "Sent in the last
    30 days" stay.

A scheduled mail is worked out as the person it belongs to at the moment
it is sent, and goes only to the address on their account. A new one
never sends anything from before it was made.

## 34. Import wells from a spreadsheet (stage 35)

Many wells can be added at once from an Excel file. Sign in to a tenant
as someone who holds Setup and may edit wells, and who is not limited to
part of the organization.

1. Open **Setup**, then **Import wells**. Press **Download the
   template** and open the file. It has three sheets: **Wells** with the
   headings and an example row, **Lists** with this tenant's statuses,
   classes and lift types, and a few lines on how to fill it in.
2. Under the example row, type three wells: the same new operator and
   new lease on each, well numbers 1, 2 and 3, and a status copied from
   the **Lists** sheet. Give one a battery and a route that do not exist
   yet. Leave the example row where it is. Save.
3. Choose the file on the page. The check shows three wells ready, and
   under "What would be added with the wells" the operator, the lease,
   the battery and the route. Nothing has been added: **Wells** still
   has what it had.
4. In the file, change one status to something that is not on the
   **Lists** sheet and make one total depth "deep". Save, press **Choose
   another file**, and choose it again. Two rows are shown as wrong, each
   with its reason, and there is no Load button.
5. Put those two right, and misspell the operator by one letter on one
   row. Choose the file again. Nothing is wrong, but the misspelling is
   listed as a second new operator and pointed out as one letter from
   the other. Correct it and choose the file once more.
6. Press **Load 3 wells**. The page says what was added, and **Loaded
   before** has a line with your name, the file's name and the counts.
7. Open **Wells**. The three are there, each with its lease, status and
   the battery and route it named. Open one: it is the same as a well
   added by hand.
8. Choose the same file again. All three rows are "Already here" and the
   page says there is nothing to load.
9. Add a fourth row to the file and choose it. One well is ready and
   three are already here; load it. Only the fourth is added.
10. Sign in as someone limited to one route and open the address
    `/setup/import-wells`. The page says importing needs an account that
    is not limited to part of the organization.

Import only adds. It never changes or removes a well, and there is no
undo: a well that should not be there is deleted from its own page. A
file may hold up to 500 wells and be up to 5 MB; a longer list is split
into files and each is loaded in turn. Loading 500 wells takes some tens
of seconds.

## 35. Messages, and writing to support (stage 36)

People of one tenant can write to each other inside the product, and to
the people who look after it. It needs two browsers (or one ordinary
window and one private window), so that two people are signed in at
once.

1. In a tenant, make two users under **Users** and give each a starter
   role (say **Pumper** and **Engineer**). Sign in as one in each
   browser. Each has **Messages** beside their name.
2. As the first, open **Messages** and press **New**. The second person
   is listed with their role; type part of their name and the list
   narrows. Choose them, write a line and press Enter.
3. In the other browser, within half a minute, **Messages** beside the
   name shows **1**. Open it: the conversation is at the top of the list
   with the start of the message, and opening it clears the count.
4. Answer. In the first browser the answer appears by itself within a
   few seconds, with nothing pressed. Write several lines with Shift and
   Enter; the line breaks are kept.
5. As the first person press **New** and choose the same person again.
   The conversation already there opens: two people have one.
6. Sign in as a third user and open the address of that conversation
   (copy it from the first browser). The page says there is no such
   conversation. Only its two people can read it.
7. As the first person, open **Wellhead Dynamics support** at the top of
   the list and write a question.
8. Sign in on the host side as the host administrator. **Support** is in
   the links with **1** beside it. Open it: the question is listed with
   the person's name and organization and marked **Waiting**. Open it;
   the heading shows their role and address. Answer.
9. In the tenant's browser the answer appears headed "Support · " and a
   first name, and **Messages** shows it as unread until it is opened.
10. On the host side, open **Users** and make a user with only the role
    **Support**. Sign in as them: the links show **Support** and nothing
    else, and the conversation is there with its answer. Support has no
    way to begin a conversation; it answers what was written.
11. Back in the tenant, open **Roles**, take **Messages** away from one
    of the two roles, and sign in again as its user. **Messages** is
    gone from beside the name. The other person still sees the
    conversation, with a sentence in place of the box saying that person
    can no longer be written to.

A message is plain text of up to 2,000 characters. It cannot be changed
or taken back, and it is kept. One person can send twenty in a minute.
Conversations between people are kept with the tenant's data;
conversations with support are kept in the host database.

## 36. Wrong passwords, and a locked account (stage 37)

Five wrong passwords in a row lock an account for five minutes.

1. In a tenant, make a user under **Users** with a password you know.
   Sign out.
2. On the sign-in page type that user's name and a wrong password.
   Expected: "That user name and password did not sign you in. After 5
   wrong tries an account is locked for 5 minutes."
3. Type a name nobody has. The sentence is the same: the page does not
   say whether there is such an account.
4. Type the wrong password for your user until you have done it five
   times, then the right one. Expected: the same sentence still. The
   account is locked, and the page does not say so in any other words.
5. Sign in as the tenant's administrator (in a private window) and open
   **Users**. That user's row shows **Locked until** and a time five
   minutes after the fifth try, and an **Unlock** button.
6. Press **Unlock**. The mark and the button go. Sign in as the user
   with the right password: it works at once.
7. Lock the account again and wait five minutes without unlocking.
   Reload **Users**: the mark has gone by itself, and the user can sign
   in.
8. Lock it once more. On the sign-in page choose **Forgot password**,
   follow the link in the message and choose a new password. The new
   password signs in straight away: a password set through the mail
   ends the lock.
9. On one account, open **Edit** and untick **Locks after wrong passwords**. That
   account never locks, however many wrong passwords are typed.

The site also holds one network address to 20 tries a minute at the
sign-in and forgot-password forms together. Send the sign-in form more
than 20 times inside a minute and the page says "Too many sign-in tries
from here. Wait a minute and try again." Those tries are not looked at
and count against no account. On your own machine every browser has the
same address, so this is easy to see; what it does on the host is in
`deploying-to-shared-hosting.md`.

## Starting with Aspire (stage 24)

Aspire is a second way to start the product for development. The first
way — the steps at the top of this guide — still works exactly as before
and needs nothing from this section.

1. In PowerShell, from the repository folder:

       dotnet run --project src/WellheadDynamics.WellStrap.AppHost

   Expected: it prints a "Login to the dashboard at ..." line and opens
   the Aspire dashboard in the browser.
2. On the dashboard's Resources page, expected:
   - `api` — Running, then Healthy once it can reach the database. It is
     on its usual address, https://localhost:44355, so sign in there as
     always.
   - `react` — Running. It rebuilds the app into the API host whenever a
     file under `react/` changes. `react-installer` beside it installs the
     packages first if they are missing.
   - `migrator` — **not started**. See step 4.
   - a few helpers Aspire adds itself (a build step and a "rebuilder" for
     each project).
3. Use the product at https://localhost:44355, then look at the
   dashboard's Structured logs, Traces and Metrics pages. Expected: the
   API's log lines, one trace per request with its database commands
   inside, and request and runtime figures.
4. The migrator changes the database, so Aspire never starts it for you.
   When a new migration has arrived: **take a backup first where this
   guide calls for one** (step 28 does), then press the start button on
   the `migrator` row. Expected: it runs once, its log shows the
   migrations applied, and it stops. Restart `api` from its row after.
5. Press Ctrl+C in the PowerShell window. Expected: the API and the
   watcher both stop.

What leaves the machine: nothing from the product. Its logs, traces and
metrics go only to the dashboard on this machine, and only when Aspire
started it; started the ordinary way it sends none. Aspire's dashboard
would by default send Microsoft figures on how the dashboard itself is
used; started from this project that is switched off. To allow it, set
`$env:ASPIRE_DASHBOARD_TELEMETRY_OPTOUT = "false"` before step 1.

Aspire needs no Docker here and starts no database: the API and the
migrator use the connection string in their own settings files, as
always.

## Checking on SQL Server (stage 22)

The tests run on a file database. This check is for the things only SQL
Server can answer: whether the upgrade to dated interests (step 28) moves
real data correctly, and how long a limited user waits on a large tenant.
It changes nothing in the product and nothing in your own databases.

What it needs: a SQL Server you can reach, and a login that may create and
drop databases. To get the index counts as well, the login must be allowed
to view the server's state; without that the check still runs and reports
the index step as failed.

1. Pick a database name that does **not** exist on the server, for example
   `WellStrapCheck`. The check refuses to touch a database that is already
   there.
2. In PowerShell, from the repository folder, with your own server in
   place of `localhost`:

       $env:WELLSTRAP_SQLSERVER_CHECK = "Server=localhost;Database=WellStrapCheck;Trusted_Connection=True;TrustServerCertificate=True"
       dotnet test test/WellheadDynamics.WellStrap.SqlServer.Check

   Expected: it runs for several minutes. Making 30,000 wells is most of
   the time.
3. Open `sql-server-check-result.txt` in
   `test/WellheadDynamics.WellStrap.SqlServer.Check/bin/Debug/net11.0/`.
   Expected: "Result: passed", every step "[passed]", a table of twelve
   measurements and a table of indexes, and a last step saying the
   database was dropped. The file names the SQL Server version and the
   database, and never the server, the login or the connection string.
4. Send the file's text back. The line to look at is "Nearly every well:
   the well list, first page" (over two seconds would mean reworking how
   queries are limited) and, since stage 23, the three lines for "Nearly
   every well" that begin "the well list report" and "the report".
5. Afterwards, clear the setting: `Remove-Item Env:WELLSTRAP_SQLSERVER_CHECK`.

If a step fails, the file says which and why, later steps say "[not run]",
and the database is still dropped. If the drop itself fails, the file says
so and names the database so you can drop it by hand.

To try a smaller size first, set `$env:WELLSTRAP_CHECK_WELLS = "2000"`.
Without `WELLSTRAP_SQLSERVER_CHECK` the check is reported as skipped and
connects to nothing, which is how it behaves in a normal `dotnet test`.

## If a step does not match

Note the step and what you saw instead. The site's log is
a file for each day in
`src/WellheadDynamics.WellStrap.HttpApi.Host/Logs/`, named `logs-YYYYMMDD.txt`.

## Before anyone else uses it: secrets

The values below are in `appsettings.json` so that development works out of the
box. They are in the repository, and the repository is public. Treat them as
known to everyone, and never use them in production.

| Setting | What it protects |
|---|---|
| `StringEncryption:DefaultPassPhrase` | The encryption of every dedicated tenant's connection string |
| `AuthServer:CertificatePassPhrase` and `openiddict.pfx` | The signing of sign-in tokens |
| `ConnectionStrings:Default` | The central database |
| The seeded `admin` password | The host administrator |

Since stage 27 the site and the upgrade command refuse to start outside
development on any of these values; `production-settings.md` lists every
setting and how to supply it.

In production, supply each one from outside the code: environment variables,
or your hosting platform's secret store. ASP.NET Core reads an environment
variable named `StringEncryption__DefaultPassPhrase` (two underscores) in place
of the setting.

Two rules about the encryption passphrase:

- The site and the upgrade command must use the same value.
- Choose it before creating real tenants and do not change it afterwards.
  Connection strings already stored cannot be decrypted with a different
  passphrase; each dedicated tenant's connection string would have to be
  entered again.
