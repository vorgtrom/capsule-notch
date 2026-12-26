using System;

namespace Capsule
{
    // One line for the foot of the panel: its words, who wrote it and the book it's from.
    public sealed class Quote
    {
        public string Text = "", Author = "", Work = "";
    }

    // The quote of the day. The quotes ship inside Capsule, so nothing is fetched and nothing is sent. Each one was
    // found in the book it names: a book in the public domain, in a translation that is too. A quote starts with a
    // capital and ends with a full stop even where the book runs on, and is otherwise word for word. Before you add
    // one, find it in the book: many famous lines were never written by the person they're pinned on.
    public static class Quotes
    {
        public const int MaxChars = 150;   // three lines of the panel

        // One a day, in this order and then round again, so an author's quotes are kept apart.
        public static readonly Quote[] All =
        {
            Of("Simplify, simplify.", "Henry David Thoreau", "Walden"),
            Of("The best way of avenging thyself is not to become like the wrong doer.", "Marcus Aurelius", "Meditations"),
            Of("Work is wholesome, and there is plenty for everyone.", "Louisa May Alcott", "Little Women"),
            Of("The journey of a thousand li commenced with a single step.", "Laozi", "Tao Te Ching"),
            Of("We are all in the gutter, but some of us are looking at the stars.", "Oscar Wilde", "Lady Windermere's Fan"),
            Of("Nothing great was ever achieved without enthusiasm.", "Ralph Waldo Emerson", "Essays"),
            Of("I'm not afraid of storms, for I'm learning how to sail my ship.", "Louisa May Alcott", "Little Women"),
            Of("It is a capital mistake to theorise before one has data.", "Arthur Conan Doyle", "The Adventures of Sherlock Holmes"),
            Of("Things do not change; we change.", "Henry David Thoreau", "Walden"),
            Of("Life is long enough, if you know how to use it.", "Seneca", "On the Shortness of Life"),
            Of("There is a stubbornness about me that never can bear to be frightened at the will of others.", "Jane Austen", "Pride and Prejudice"),
            Of("Men are disturbed not by the things which happen, but by the opinions about the things.", "Epictetus", "Enchiridion"),
            Of("When angry, count four; when very angry, swear.", "Mark Twain", "Pudd'nhead Wilson"),
            Of("What do we live for, if it is not to make life less difficult to each other?", "George Eliot", "Middlemarch"),
            Of("A laugh's the wisest, easiest answer to all that's queer.", "Herman Melville", "Moby-Dick"),
            Of("He who knows other men is discerning; he who knows himself is intelligent.", "Laozi", "Tao Te Ching"),
            Of("Human felicity is produced not so much by great pieces of good fortune that seldom happen, as by little advantages that occur every day.", "Benjamin Franklin", "Autobiography"),
            Of("Receive wealth or prosperity without arrogance; and be ready to let it go.", "Marcus Aurelius", "Meditations"),
            Of("I try all things; I achieve what I can.", "Herman Melville", "Moby-Dick"),
            Of("I can resist everything except temptation.", "Oscar Wilde", "Lady Windermere's Fan"),
            Of("Isn't it nice to think that tomorrow is a new day with no mistakes in it yet?", "L. M. Montgomery", "Anne of Green Gables"),
            Of("Our life is frittered away by detail.", "Henry David Thoreau", "Walden"),
            Of("There is nothing more deceptive than an obvious fact.", "Arthur Conan Doyle", "The Adventures of Sherlock Holmes"),
            Of("There is nothing either good or bad, but thinking makes it so.", "William Shakespeare", "Hamlet"),
            Of("Insist on yourself; never imitate.", "Ralph Waldo Emerson", "Essays"),
            Of("Few things are harder to put up with than the annoyance of a good example.", "Mark Twain", "Pudd'nhead Wilson"),
            Of("There is no such thing on earth as an uninteresting subject; the only thing that can exist is an uninterested person.", "G. K. Chesterton", "Heretics"),
            Of("The soul is dyed by the thoughts.", "Marcus Aurelius", "Meditations"),
            Of("Take nothing on its looks; take everything on evidence. There's no better rule.", "Charles Dickens", "Great Expectations"),
            Of("He who overcomes others is strong; he who overcomes himself is mighty.", "Laozi", "Tao Te Ching"),
            Of("Life appears to me too short to be spent in nursing animosity or registering wrongs.", "Charlotte Bront\u00EB", "Jane Eyre"),
            Of("As if you could kill time without injuring eternity.", "Henry David Thoreau", "Walden"),
            Of("Experience is the name everyone gives to their mistakes.", "Oscar Wilde", "Lady Windermere's Fan"),
            Of("The only way to have a friend is to be one.", "Ralph Waldo Emerson", "Essays"),
            Of("Ignorance is the parent of fear.", "Herman Melville", "Moby-Dick"),
            Of("We know what we are, but know not what we may be.", "William Shakespeare", "Hamlet"),
            Of("The little things are infinitely the most important.", "Arthur Conan Doyle", "The Adventures of Sherlock Holmes"),
            Of("No longer talk at all about the kind of man that a good man ought to be, but be such.", "Marcus Aurelius", "Meditations"),
            Of("Never do tomorrow what you can do today. Procrastination is the thief of time.", "Charles Dickens", "David Copperfield"),
            Of("Nothing so needs reforming as other people's habits.", "Mark Twain", "Pudd'nhead Wilson"),
            Of("Those who are happiest are those who do the most for others.", "Booker T. Washington", "Up from Slavery"),
            Of("Why should we be in such desperate haste to succeed and in such desperate enterprises?", "Henry David Thoreau", "Walden"),
            Of("Looking forward to things is half the pleasure of them.", "L. M. Montgomery", "Anne of Green Gables"),
            Of("There is a tide in the affairs of men.", "William Shakespeare", "Julius Caesar"),
            Of("Resolve to perform what you ought; perform without fail what you resolve.", "Benjamin Franklin", "Autobiography"),
            Of("The years teach much which the days never know.", "Ralph Waldo Emerson", "Essays"),
            Of("What we call our despair is often only the painful eagerness of unfed hope.", "George Eliot", "Middlemarch"),
            Of("Fire tries gold, misfortune tries brave men.", "Seneca", "On Providence"),
            Of("If it is not right, do not do it: if it is not true, do not say it.", "Marcus Aurelius", "Meditations"),
            Of("I would always rather be happy than dignified.", "Charlotte Bront\u00EB", "Jane Eyre"),
            Of("Who can make the muddy water clear? Let it be still, and it will gradually become clear.", "Laozi", "Tao Te Ching"),
            Of("Habit is habit, and not to be flung out of the window by any man, but coaxed downstairs a step at a time.", "Mark Twain", "Pudd'nhead Wilson"),
            Of("Only that day dawns to which we are awake.", "Henry David Thoreau", "Walden"),
            Of("They who dream by day are cognizant of many things which escape those who dream only by night.", "Edgar Allan Poe", "Eleonora"),
            Of("We none of us expect to be in smooth water all our days.", "Jane Austen", "Persuasion"),
            Of("The reward of a thing well done, is to have done it.", "Ralph Waldo Emerson", "Essays"),
        };

        static Quote Of(string text, string author, string work) { return new Quote { Text = text, Author = author, Work = work }; }

        // The same one all day, by the PC's own date.
        public static Quote ForDay(DateTime day)
        {
            int n = (int)(day.Date.Ticks / TimeSpan.TicksPerDay);
            return All[n % All.Length];
        }
    }
}
