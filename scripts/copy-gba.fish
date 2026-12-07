#!/usr/bin/env fish

set SRC "$HOME/Downloads"
set DST "/media/acestus/INFUSE/games/Game-Boy-Advance"

if not mountpoint -q /media/acestus/INFUSE
    echo "INFUSE is not mounted"
    exit 1
end

if not test -w "$DST"
    echo "INFUSE is not writable; stopping safely"
    findmnt -T /media/acestus/INFUSE -o SOURCE,TARGET,FSTYPE,OPTIONS
    exit 1
end

mkdir -p "$DST"

set files \
"Disney Princess.zip" \
"Disney Princess - Royal Adventure.zip" \
"Disney's American Dragon Jake Long - Rise of the Huntsclan!.zip" \
"Disney's Brother Bear.zip" \
"Disney's Cinderella - Magical Dreams.zip" \
"Disney's Finding Nemo.zip" \
"Disney's Finding Nemo - The Continuing Adventures.zip" \
"Disney's Haunted Mansion.zip" \
"Disney's Kim Possible - Revenge of Monkey Fist.zip" \
"Disney's Kim Possible 2 - Drakken's Demise.zip" \
"Disney's Kim Possible 3 - Team Possible.zip" \
"Disney's Magical Quest.zip" \
"Disney's Magical Quest 2.zip" \
"Disney's Magical Quest 3 Starring Mickey & Donald.zip" \
"Disney's Peter Pan - Return to Neverland.zip" \
"Disney's Tarzan - Return to the Jungle.zip" \
"Disney's The Lion King 1.5.zip" \
"Disney's Treasure Planet.zip" \
"Winnie the Pooh's Rumbly Tumbly Adventure.zip"

for file in $files
    set source "$SRC/$file"
    set target "$DST/$file"

    if not test -f "$source"
        echo "MISSING: $file"
    else if test -e "$target"
        echo "SKIP existing: $file"
    else
        echo "COPY: $file"
        cp -v -- "$source" "$target"

        if test $status -ne 0
            echo "Copy failed; stopping"
            exit 1
        end
    end
end

sync
echo "Finished."
