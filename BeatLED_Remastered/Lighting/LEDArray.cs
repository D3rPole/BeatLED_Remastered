namespace BeatLED_Remastered.Lighting
{
    public class LEDArray
    {
        private RGB[] LEDs;
        public LEDArray(uint count)
        {
            LEDs = new RGB[count];
            for(int i = 0; i < count; i++)
            {
                LEDs[i] = new RGB();
            }
        }
        
        public void Fill(RGB color)
        {
            for(int i = 0; i < LEDs.Length; i++)
            {
                LEDs[i] = color;
            }
        }

        public void FillRange(int startIndex, int endIndex, RGB color)
        {
            if(startIndex < 0) startIndex = 0;
            if(endIndex >= LEDs.Length) endIndex = LEDs.Length - 1;
            if (startIndex < endIndex) return;
            for(int i = startIndex; i <= endIndex; i++)
            {
                LEDs[i] = color;
            }
        }

        public void Clear()
        {
            Fill(new RGB(0, 0, 0));
        }

        public void SetLED(int index, RGB color)
        {
            if(index >= 0 && index < LEDs.Length)
            {
                LEDs[index] = color;
            }
        }

        public void GetLED(int index, out RGB color)
        {
            if(index >= 0 && index < LEDs.Length)
            {
                color = LEDs[index];
            }
            else
            {
                color = new RGB(0, 0, 0);
            }
        }

        public int GetLength()
        {
            return LEDs.Length;
        }
    }
}
