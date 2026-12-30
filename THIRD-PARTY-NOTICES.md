# Third-party notices

SharpConsoleUI is MIT licensed, see [LICENSE.txt](LICENSE.txt). It includes the work of others listed here,
each under its own license. NuGet packages that it only references are not listed: they arrive with their own.

## Terminal.Gui

https://github.com/gui-cs/Terminal.Gui

- `SharpConsoleUI/Drivers/MouseFlags.cs`: the names of the mouse events
- `SharpConsoleUI/Helpers/SequenceHelper.cs`: part of the mouse reading on Windows
- `SharpConsoleUI/Helpers/KeyCode.cs`: the key codes

These files have been changed since.

```
Copyright 2007-2011 Novell Inc
Copyright 2017 Microsoft Corp

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## Wcwidth

https://github.com/spectreconsole/wcwidth

How many cells a character takes. Its source is compiled into the library.

```
MIT License

Copyright Patrik Svensson. Phil Scott

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## DejaVu Sans Mono

https://dejavu-fonts.github.io/

The font for exported images. Copyright (c) 2003 by Bitstream, Inc. DejaVu changes are in public domain.
The full license is in
[DejaVuSansMono-LICENSE.txt](SharpConsoleUI/Resources/Fonts/DejaVuSansMono-LICENSE.txt), and inside the library
next to the font.

## FIGlet fonts

http://www.figlet.org/

- `small.flf` by Glenn Chappell
- `standard.flf` by Glenn Chappell and Ian Chai, modified by John Cowan
- `banner.flf`, which is the font "Doom" by Frans P. de Vries

"Permission is hereby given to modify this font, as long as the modifier's name is placed on a comment line."
The comments of each file are kept.
